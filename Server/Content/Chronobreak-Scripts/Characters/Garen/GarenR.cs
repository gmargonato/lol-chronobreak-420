using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerLib.Services;

// Garen R - Demacian Justice (4.20)
// Owns: Spells.GarenR, Spells.GarenRPreCast, Spells.GarenRVOMarker, Buffs.GarenRKillCheck
// Reference data: Content/GameClient/DATA/Characters/Garen/Spells/GarenR.ini & GarenRPreCast.ini
//   Effect1Amount[level] = flat base damage (175 / 350 / 525)
//   Effect2Amount[level] = missing-health divisor (3.5 / 3 / 2.5) -> damage += missingHP / divisor
// Custom: +3% total damage for each champion kill the target has this game, up to +30%.
// Particles (Base skin only, verified to exist on disk under Skins/Base/Particles):
//   Garen_Base_R_Indicator.troy, Garen_Base_R_Sword_Tar.troy, Garen_Base_R_Tar_Impact.troy
//   Garen_Base_R_Champ_Kill.troy, Garen_Base_R_Champ_Death.troy

namespace Chronobreak.GameServer.Scripting.CSharp.Content.Garen
{
    // Internal helper, uniquely named/namespaced to avoid colliding with other Garen spell files
    // being written concurrently in this same folder.
    internal static class GarenRFx
    {
        internal static string Skin(AttackableUnit unit) => GetSkinID(unit) switch
        {
            _ => "Base" // only Base skin ships R particles on disk; all skins fall back to it
        };

        internal static void At(ObjAIBase owner, AttackableUnit bindTarget, string particleName, string boneName = "")
        {
            var fx = new EffectEmitter("Garen", particleName, owner, bindTarget, bindTarget,
                boneName: boneName, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx(new[] { fx }, owner.NetId);
        }

        private const float BonusPerKill = 0.03f;
        private const float MaxKillBonus = 0.30f;

        internal static float KillMultiplier(AttackableUnit target) =>
            1f + System.Math.Min(MaxKillBonus, BonusPerKill * ((target as Champion)?.ChampionStatistics.Kills ?? 0));

        /// <summary>
        /// Shared Demacian Justice cast + damage logic, used by both GarenR and GarenRPreCast
        /// in case either one ends up wired as the player-facing cast by Garen's CharScript.
        /// </summary>
        internal static void CastIndicator(ObjAIBase owner, AttackableUnit target)
        {
            string skin = Skin(owner);
            At(owner, target, $"garen_{skin}_r_indicator".ToLowerInvariant());
            At(owner, target, $"garen_{skin}_r_sword_tar".ToLowerInvariant());
        }

        internal static void Execute(ObjAIBase owner, AttackableUnit target, Spell spell, int level)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            float flatDamage = spell.Data.Effect1Amount[rank];
            float divisor = spell.Data.Effect2Amount[rank];

            float maxHp = GetMaxHealth(target);
            float currentHp = GetHealth(target);
            float missingHp = maxHp - currentHp;
            float damage = flatDamage + (divisor > 0f ? missingHp / divisor : 0f);
            damage *= KillMultiplier(target);

            Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL,
                DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            At(owner, target, $"garen_{Skin(owner)}_r_tar_impact".ToLowerInvariant());

            if (target.Stats.IsDead)
            {
                GarenRKillCheckFx.Show(owner, target);
            }
        }
    }

    /// <summary>
    /// Kill/death callout particles for a Demacian Justice execute. Minimal self-contained helper,
    /// not a registered spell slot, called directly from GarenRFx.Execute.
    /// </summary>
    internal static class GarenRKillCheckFx
    {
        internal static void Show(ObjAIBase owner, AttackableUnit target)
        {
            GarenRFx.At(owner, owner, $"garen_{GarenRFx.Skin(owner)}_r_champ_kill".ToLowerInvariant());
            GarenRFx.At(owner, target, $"garen_{GarenRFx.Skin(owner)}_r_champ_death".ToLowerInvariant());
        }
    }
}

namespace Spells
{
    using Chronobreak.GameServer.Scripting.CSharp.Content.Garen;

    public class GarenR : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            float flatDamage = spell.Data.Effect1Amount[rank];
            float divisor = spell.Data.Effect2Amount[rank];
            float missingHp = target?.Stats != null
                ? System.Math.Max(0f, target.Stats.HealthPoints.Total - target.Stats.CurrentHealth)
                : 0f;
            float damage = flatDamage + (divisor > 0f ? missingHp / divisor : 0f);
            return target != null ? damage * GarenRFx.KillMultiplier(target) : damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            int rank = System.Math.Clamp(level, 1, 3);
            float flatDamage = spell.Data.Effect1Amount[rank];
            float divisor = spell.Data.Effect2Amount[rank];
            float missingHp = System.Math.Max(0f, c.Stats.HealthPoints.Total - c.Stats.CurrentHealth);
            float raw = (flatDamage + (divisor > 0f ? missingHp / divisor : 0f)) * GarenRFx.KillMultiplier(c);
            float mr = c.Stats.MagicResist.Total;
            float mult = mr >= 0f ? 100f / (100f + mr) : 2f - 100f / (100f - mr);
            float expected = raw * mult;
            if (c.Stats.CurrentHealth <= expected * 1.05f) return true;
            if (c.Stats.CurrentHealth > expected * 1.6f) return false;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            if (target != null)
            {
                GarenRFx.CastIndicator(owner, target);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            GarenRFx.Execute(owner, target, spell, level);
        }
    }

    /// <summary>
    /// 4.20 data file for the Demacian Justice windup/pre-cast stage (GarenRPreCast.ini) carries the
    /// same Effect1/Effect2 damage amounts as GarenR.ini, so this stage can also resolve the hit
    /// directly if Garen's CharScript wires the player's R click to this spell instead of GarenR.
    /// </summary>
    public class GarenRPreCast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            if (target != null)
            {
                GarenRFx.CastIndicator(owner, target);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            GarenRFx.Execute(owner, target, spell, level);
        }
    }

    /// <summary>
    /// GarenRVOMarker.ini/.lua contain no particle preload and no gameplay effect data - it is a
    /// voice-over marker only (triggers a VO line client-side on cast). No server-side audio
    /// playback API was found, so this is a minimal no-op placeholder kept only so the spell name
    /// resolves if the data files ever reference it directly.
    /// </summary>
    public class GarenRVOMarker : SpellScript
    {
        public override void SelfExecute()
        {
        }
    }
}
