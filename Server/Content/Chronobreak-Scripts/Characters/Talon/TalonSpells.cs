// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Talon).
// Numbers come from the 4.20 spell data: TalonNoxianDiplomacy.ini, TalonRake.ini,
// TalonRakeMissileTwo.ini, TalonCutthroat.ini, TalonShadowAssault.ini,
// TalonShadowAssaultMisOne.ini, TalonShadowAssaultMisTwo.ini.
// EffectNAmount is 1-based (index 0 is Level0).
#nullable enable
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Noxian Diplomacy. The next basic attack deals bonus damage and starts a bleed.
    public class TalonNoxianDiplomacy : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float dmg = data.Effect2Amount[rank] + bonusAd * 0.3f;
            if (target is Champion)
            {
                dmg += data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            }
            return dmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.TalonNoxianDiplomacyBuff(), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // The overridden swing. Chronobreak replaces the attack, so the swing has to deal its own damage.
    public class TalonNoxianDiplomacyAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // An empowered attack, not a spell: it goes through spell shields.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ApplyDamage(owner, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);
        }
    }

    // W — Rake. Extra slot 1 goes out, extra slot 2 comes back.
    public class TalonRake : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            return (data.Effect1Amount[rank] + bonusAd * 0.6f) * 2f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "TalonRakeMissileOne", Range: 700);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Only the blades hit, so only they break a spell shield.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            TalonKit.ClearRake(owner);
            foreach (float angle in new[] { 20f, 0f, -20f })
            {
                Vector3 pos = GetPointByUnitFacingOffset(owner, 750f, angle);
                SpellCast(owner, default, pos, pos, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
            }
        }
    }

    public class TalonRakeMissileOne : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!IsValidEnemyTarget(owner, target))
            {
                return;
            }
            if (!TalonKit.ClaimRakeOut(owner, target))
            {
                return;
            }
            TalonKit.RakeHit(owner, attacker, target);
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 2, SpellSlotType.ExtraSlots, rank,
                true, true, false, false, false, true, missile.Position3D);
        }
    }

    public class TalonRakeMissileTwo : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!IsValidEnemyTarget(owner, target))
            {
                return;
            }
            if (!TalonKit.ClaimRakeBack(owner, target))
            {
                return;
            }
            TalonKit.RakeHit(owner, attacker, target);
        }
    }

    // E — Cutthroat. Blink behind the target, slow them, and amplify Talon's damage.
    public class TalonCutthroat : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
            CastingBreaksStealth = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 facing = target.Direction;
            facing.Y = 0;
            if (facing.LengthSquared() < 0.01f)
            {
                facing = target.Position3D - owner.Position3D;
                facing.Y = 0;
            }
            if (facing.LengthSquared() < 0.01f)
            {
                facing = new Vector3(1f, 0f, 0f);
            }
            facing = Vector3.Normalize(facing);
            Vector3 behind = target.Position3D - facing * 180f;
            if (!IsPathable(behind))
            {
                behind = target.Position3D + facing * 180f;
            }
            Vector3 from = owner.Position3D;
            SpellEffectCreate(out _, out _, "talon_E_cast.troy", default, GetTeamID_CS(owner), 1, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, default, default, from, default, default, from, true, false, false, false, false);
            TeleportToPosition(owner, behind);
            SpellEffectCreate(out _, out _, "talon_E_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, target, default, default, target, default, default, true, false, false, false, false);
            AddBuff(attacker, target, new Buffs.TalonSlow(-data.Effect4Amount[rank] / 100f), 1, 1, data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            AddBuff(attacker, target, new Buffs.TalonDamageAmp(1f + data.Effect2Amount[rank] / 100f), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            if (target is Champion && !target.Stats.IsDead)
            {
                IssueOrder(owner, OrderType.AttackTo, default, target);
            }
        }
    }

    // R — Shadow Assault. Eight blades out, eight half-angle blades, eight return when stealth ends.
    public class TalonShadowAssault : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            return (data.Effect1Amount[rank] + bonusAd * 0.75f) * 2f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        private static readonly float[] OuterAngles = { 0f, 45f, 90f, 135f, 180f, -135f, -90f, -45f };
        private static readonly float[] HalfAngles = { 22.5f, 67.5f, 112.5f, 157.5f, -157.5f, -112.5f, -67.5f, -22.5f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = false,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            TalonKit.RememberUlt(owner, data.Effect1Amount[rank] + bonusAd * 0.75f);
            TalonKit.ClearUlt(owner);

            float outerRange = owner.GetSpell("TalonShadowAssaultMisOne")?.Data.CastRange[0] ?? 575f;
            float halfRange = owner.GetSpell("TalonShadowAssaultMisOneHalf")?.Data.CastRange[0] ?? outerRange;
            if (outerRange < 50f) outerRange = 575f;
            if (halfRange < 50f) halfRange = outerRange;

            var returns = new Vector3[OuterAngles.Length];
            for (int i = 0; i < OuterAngles.Length; i++)
            {
                returns[i] = GetPointByUnitFacingOffset(owner, outerRange, OuterAngles[i]);
                SpellCast(owner, default, returns[i], returns[i], 3, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
            }
            foreach (float angle in HalfAngles)
            {
                Vector3 pos = GetPointByUnitFacingOffset(owner, halfRange, angle);
                SpellCast(owner, default, pos, pos, 5, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
            }

            float speed = data.Effect3Amount[rank] / 100f;
            float duration = data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : 2.5f;
            float cooldown = data.Cooldown[rank] * (1f + GetPercentCooldownMod(owner));
            AddBuff(owner, owner, new Buffs.TalonShadowAssaultMisBuff(returns, rank), 1, 1, 10f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.TalonShadowAssaultAnimBuff(), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.TalonShadowAssaultBuff(speed, cooldown), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class TalonShadowAssaultToggle : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            CastingBreaksStealth = false,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.TalonShadowAssaultBuff), owner, 0);
        }
    }

    public class TalonShadowAssaultMisOne : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            TalonKit.UltHit(owner, attacker, target, returning: false);
        }
    }

    public class TalonShadowAssaultMisOneHalf : TalonShadowAssaultMisOne
    {
    }

    public class TalonShadowAssaultMisTwo : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            TalonKit.UltHit(owner, attacker, target, returning: true);
        }
    }

    internal static class TalonKit
    {
        private static readonly Dictionary<uint, HashSet<uint>> RakeOut = new();
        private static readonly Dictionary<uint, HashSet<uint>> RakeBack = new();
        private static readonly Dictionary<uint, HashSet<uint>> UltOut = new();
        private static readonly Dictionary<uint, HashSet<uint>> UltBack = new();
        private static readonly Dictionary<uint, float> UltDamage = new();

        public static void ClearRake(ObjAIBase talon)
        {
            Clear(RakeOut, talon.NetId);
            Clear(RakeBack, talon.NetId);
        }

        public static bool ClaimRakeOut(ObjAIBase talon, AttackableUnit target) => Claim(RakeOut, talon.NetId, target.NetId);

        public static bool ClaimRakeBack(ObjAIBase talon, AttackableUnit target) => Claim(RakeBack, talon.NetId, target.NetId);

        public static void ClearUlt(ObjAIBase talon) => Clear(UltOut, talon.NetId);

        public static void ClearUltBack(ObjAIBase talon) => Clear(UltBack, talon.NetId);

        public static void RememberUlt(ObjAIBase talon, float damage) => UltDamage[talon.NetId] = damage;

        public static void RakeHit(ObjAIBase talon, ObjAIBase caster, AttackableUnit target)
        {
            int rank = System.Math.Clamp(GetSlotSpellLevel(talon, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = talon.Spells.W.Data;
            float bonusAd = GetTotalAttackDamage(talon) - GetBaseAttackDamage(talon);
            float damage = data.Effect1Amount[rank] + bonusAd * 0.6f;
            ApplyDamage(caster, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, caster);
            float duration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 2f;
            AddBuff(caster, target, new Buffs.TalonSlow(-data.Effect2Amount[rank] / 100f), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }

        public static void UltHit(ObjAIBase talon, ObjAIBase caster, AttackableUnit target, bool returning)
        {
            if (!IsValidEnemyTarget(talon, target))
            {
                return;
            }
            if (!Claim(returning ? UltBack : UltOut, talon.NetId, target.NetId))
            {
                return;
            }
            float damage = UltDamage.TryGetValue(talon.NetId, out float stored) ? stored : 0f;
            if (damage <= 0f)
            {
                return;
            }
            ApplyDamage(caster, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, caster);
        }

        private static void Clear(Dictionary<uint, HashSet<uint>> sets, uint id)
        {
            if (!sets.TryGetValue(id, out var set))
            {
                sets[id] = set = new HashSet<uint>();
            }
            set.Clear();
        }

        private static bool Claim(Dictionary<uint, HashSet<uint>> sets, uint ownerId, uint targetId)
        {
            if (!sets.TryGetValue(ownerId, out var set))
            {
                sets[ownerId] = set = new HashSet<uint>();
            }
            return set.Add(targetId);
        }
    }
}

namespace Buffs
{
    public class TalonNoxianDiplomacyBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonNoxianDiplomacy",
            BuffTextureName = "Armsmaster_Empower.dds",
        };

        public override void OnActivate()
        {
            if (owner is not ObjAIBase talon)
            {
                return;
            }
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, talon, 1, true);
            SealSpellSlot(0, SpellSlotType.SpellSlots, talon, true, SpellbookType.SPELLBOOK_CHAMPION);
            SetSlotSpellCooldownTimeVer2(0f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, talon, false);
            CancelAutoAttack(talon, true);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase talon)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(talon, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = talon.Spells.Q.Data;
            float bonusAd = GetTotalAttackDamage(talon) - GetBaseAttackDamage(talon);
            damageAmount += data.Effect2Amount[rank] + bonusAd * 0.3f;
            if (target is Champion)
            {
                float bleedDuration = data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : 6f;
                float perSecond = (data.Effect1Amount[rank] + bonusAd * data.Coefficient) / bleedDuration;
                AddBuff(talon, target, new TalonBleedBuff(perSecond), 1, 1, bleedDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            }
            SpellBuffRemove(owner, nameof(TalonNoxianDiplomacyBuff), talon, 0);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
            if (owner is not ObjAIBase talon)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(talon, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float cooldown = talon.Spells.Q.Data.Effect4Amount[rank] * (1f + GetPercentCooldownMod(talon));
            SealSpellSlot(0, SpellSlotType.SpellSlots, talon, false, SpellbookType.SPELLBOOK_CHAMPION);
            SetSlotSpellCooldownTimeVer2(System.Math.Max(0f, cooldown), 0, SpellSlotType.SpellSlots,
                SpellbookType.SPELLBOOK_CHAMPION, talon, false);
        }
    }

    public class TalonBleedBuff : BuffScript
    {
        private readonly float perSecond;
        private int ticks;
        private float nextTick;

        public TalonBleedBuff(float perSecond = 0)
        {
            this.perSecond = perSecond;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Bleed",
            BuffTextureName = "TalonNoxianDiplomacy.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            nextTick = GetGameTime() + 1f;
            Tick();
            AddUnitPerceptionBubble(attacker.Team, 400f, owner, 6f, null, null, true);
        }

        public override void OnUpdateActions()
        {
            if (ticks >= 6 || GetGameTime() < nextTick)
            {
                return;
            }
            nextTick += 1f;
            Tick();
        }

        private void Tick()
        {
            if (ticks >= 6 || attacker is not ObjAIBase talon)
            {
                return;
            }
            ticks++;
            ApplyDamage(talon, owner, perSecond, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PERIODIC,
                1, 0, 0, false, false, talon);
        }
    }

    public class TalonDamageAmp : BuffScript
    {
        private readonly float multiplier;

        public TalonDamageAmp(float multiplier = 1f)
        {
            this.multiplier = multiplier;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "talon_E_tar_dmg.troy" },
            BuffName = "TalonDamageAmp",
            BuffTextureName = "TalonCutthroat.dds",
        };

        public override void OnActivate()
        {
            ApiEventManager.OnPreMitigationDamage.AddListener(this, owner, Amplify);
        }

        private void Amplify(DamageData damage)
        {
            if (damage.Attacker == attacker)
            {
                damage.Damage *= multiplier;
            }
        }
    }

    public class TalonSlow : BuffScript
    {
        private readonly float moveSpeedMod;

        public TalonSlow(float moveSpeedMod = 0, float attackSpeedMod = 0)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_SLOW.TROY" },
            BuffName = "Slow",
            BuffTextureName = "Chronokeeper_Timestop.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class TalonRake : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonRake",
        };
    }

    public class TalonRakeReturn : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonRakeReturn",
        };
    }

    public class TalonShadowAssaultBuff : BuffScript
    {
        private readonly float moveSpeed;
        private readonly float cooldown;
        private Fade? fade;

        public TalonShadowAssaultBuff(float moveSpeed = 0.4f, float cooldown = 0f)
        {
            this.moveSpeed = moveSpeed;
            this.cooldown = cooldown;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonDisappear",
            BuffTextureName = "TalonShadowAssault.dds",
        };

        public override void OnActivate()
        {
            fade = PushCharacterFade(owner, 0.2f, 0.1f);
            SetStealthed(owner, true);
            SetGhosted(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetStealthed(owner, true);
            SetGhosted(owner, true);
            IncPercentMovementSpeedMod(owner, moveSpeed);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName is nameof(Spells.TalonShadowAssault) or nameof(Spells.TalonShadowAssaultToggle))
            {
                return;
            }
            if (spellVars.TriggersSpellCasts)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            SetGhosted(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
            if (owner is not ObjAIBase talon)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, talon, nameof(TalonShadowAssaultMisBuff)) > 0)
            {
                SpellBuffRemove(owner, nameof(TalonShadowAssaultMisBuff), talon, 0);
            }
            SetSpell(talon, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.TalonShadowAssault));
            SetSlotSpellCooldownTimeVer2(System.Math.Max(0f, cooldown), 3, SpellSlotType.SpellSlots,
                SpellbookType.SPELLBOOK_CHAMPION, talon, true);
        }
    }

    public class TalonShadowAssaultAnimBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonShadowAssaultAnimBuff",
        };

        public override void OnActivate()
        {
            PlayAnimation("Spell4", 1f, owner, false, true, false);
            if (owner is ObjAIBase talon)
            {
                SetSpell(talon, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.TalonShadowAssaultToggle));
                SetSlotSpellCooldownTimeVer2(0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, talon, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            UnlockAnimation(owner, true);
        }
    }

    public class TalonShadowAssaultMisBuff : BuffScript
    {
        private readonly Vector3[] blades;
        private readonly int rank;
        private bool returned;

        public TalonShadowAssaultMisBuff(Vector3[]? blades = null, int rank = 1)
        {
            this.blades = blades ?? System.Array.Empty<Vector3>();
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalonShadowAssaultMisBuff",
            BuffTextureName = "22.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (returned || owner is not ObjAIBase talon)
            {
                return;
            }
            returned = true;
            Spells.TalonKit.ClearUltBack(talon);
            foreach (Vector3 pos in blades)
            {
                SpellCast(talon, talon, talon.Position3D, talon.Position3D, 4, SpellSlotType.ExtraSlots, rank,
                    true, true, false, false, false, true, pos);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptTalon : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3]; // E -> W -> Q -> R
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (target.HasBuffType(BuffType.SLOW) || target.HasBuffType(BuffType.STUN)
                || target.HasBuffType(BuffType.SNARE) || target.HasBuffType(BuffType.SUPPRESSION))
            {
                damageAmount *= 1.1f;
            }
        }
    }
}
