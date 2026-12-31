using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace GarenEInternal
{
    // Uniquely-named helper for GarenE/GarenECancel only - do not reuse from other Garen spell files.
    internal static class GarenEFx
    {
        // Only E_Spin has a Skin06 (Steel Legion) particle override on disk; E_Cas and E_Tar
        // always resolve to the Base filenames regardless of skin.
        internal static string SpinSkin(AttackableUnit unit) => GetSkinID(unit) switch
        {
            6 => "Skin06", _ => "Base"
        };
    }
}

namespace Spells
{
    // Judgment (cast): starts the 3 second spin. Recast (while spinning) swaps this slot for
    // GarenECancel, which stops the spin early. The full cooldown starts when the spin ends or is
    // cancelled (as in Riot's converted script), so cancelling early does not shorten it.
    public class GarenE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float basePerSec = data.Effect1Amount[rank];
            float spinDuration = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 3f;
            float adRatio = data.Effect3Amount[rank] / 100f;
            float totalAd = GetTotalAttackDamage(owner);
            float damage = (basePerSec + adRatio * totalAd) * spinDuration;
            if (target is Minion { IsLaneMinion: true })
            {
                damage *= data.Effect4Amount[rank] / 100f;
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "SteellegionGaren" }
        };

        public override void SelfExecute()
        {

            var cas = new EffectEmitter("Garen", "garen_base_e_cas.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([cas], owner.NetId);

            float cooldown = spell.GetCooldown(level);
            SetSpell(owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(GarenECancel));
            owner.Spells.E.SetCooldown(0);

            // Effect2 = spin duration (3s at every rank in 4.20 data, 1-indexed).
            int rank = System.Math.Clamp(level, 1, 5);
            float spinDuration = spell.Data.Effect2Amount[rank];
            AddBuff(owner, owner, new Buffs.GarenE(cooldown), 1, 1, spinDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // Recast of GarenE while spinning: ends Judgment early.
    public class GarenECancel : SpellScript
    {
        public override void SelfExecute()
        {
            SpellBuffClear(owner, nameof(Buffs.GarenE));
        }
    }
}

namespace Buffs
{
    public class GarenE : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenE",
            BuffTextureName = "Garen_KeepingthePeace.dds",
        };

        private readonly float cooldownOnCast;
        private EffectEmitter spin;
        private float lastTick;
        private int ticks;
        private bool slowedByMinion;
        private static readonly System.Random CritRoll = new();
        private const float TickInterval = 0.5f;
        private const int TotalTicks = 6;

        public GarenE(float cooldownOnCast = default)
        {
            this.cooldownOnCast = cooldownOnCast;
        }

        public override void OnActivate()
        {
            var ai = (ObjAIBase)owner;
            string skin = GarenEInternal.GarenEFx.SpinSkin(owner);
            // No "buffbone_glb_weapon_1" (or any such bone) exists anywhere in Garen's data; bind to
            // root like the legacy converted script did, rather than an invented bone name.
            spin = new EffectEmitter("Garen", $"garen_{skin.ToLowerInvariant()}_e_spin.troy", owner, owner, owner,
                boneName: "", flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([spin], owner.NetId);

            SetGhosted(owner, true);
            SetCanAttack(owner, false);
            OverrideAnimation("Run", "Spell3", owner);
            OverrideAnimation("Idle1", "Spell3", owner);
            // The clip is as long as the spin (3.03 s): once, at its own speed. Replaying it restarts the first turn.
            // A time of 0 through the script function plays at speed 0: a frozen pose. Ask for speed 1.
            owner.PlayAnimation("Spell3", 0, speedScale: 1, flags: GameServerCore.Enums.AnimationFlags.Lock);
        }

        public override void OnDeactivate(bool expired)
        {
            var ai = (ObjAIBase)owner;
            SetSpell(ai, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.GarenE));
            SetGhosted(owner, false);
            SetCanAttack(owner, true);
            StopCurrentOverrideAnimation("Spell3", owner, false);
            ClearOverrideAnimation("Run", owner);
            ClearOverrideAnimation("Idle1", owner);
            ai.Spells.E.SetCooldown(cooldownOnCast);
            spin?.SetToRemove();
            slowedByMinion = false;
        }

        public override void OnUpdateStats()
        {
            if (slowedByMinion)
            {
                IncPercentMovementSpeedMod(owner, -0.20f);
            }
        }

        public override void OnUpdateActions()
        {
            var ai = (ObjAIBase)owner;
            // Six ticks over the 3s spin, the first as it starts.
            if (ticks >= TotalTicks || !Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.ExecutePeriodically(TickInterval, ref lastTick, true)) return;
            ticks++;

            var originSpell = Buff.OriginSpell;
            if (originSpell == null) return;
            int rank = System.Math.Clamp(originSpell.Level, 1, 5);
            float baseDamage = originSpell.Data.Effect1Amount[rank];
            float adRatio = originSpell.Data.Effect3Amount[rank] / 100f;
            float minionRatio = originSpell.Data.Effect4Amount[rank] / 100f;
            // Effect3 is a ratio of TOTAL attack damage (not bonus AD only).
            float totalAD = GetTotalAttackDamage(ai);
            // Effect1/Effect3 are PER-SECOND amounts; split evenly across however many ticks occur
            // per second so the per-second total paid out stays exact regardless of tick rate.
            float ticksPerSecond = 1f / TickInterval;

            bool touchingMinionOrMonster = false;

            foreach (var unit in Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.GetUnitsInArea(owner, owner.Position3D, 325,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectNeutral))
            {
                if (unit == owner || unit.Stats.IsDead) continue;
                if (!(unit is Champion) && !CanSeeTarget(ai, unit) && GetStealthed(unit)) continue;

                // Judgment can critically strike; only the attack damage part is multiplied.
                bool crit = CritRoll.Next(0, 100) < ai.Stats.CriticalChance.Total * 100;
                float adDamage = adRatio * totalAD * (crit ? ai.Stats.CriticalDamage.Total : 1f);
                float damage = (baseDamage + adDamage) / ticksPerSecond;
                // "25% less damage to minions" - only true minions are reduced; neutral monsters and
                // other non-champion targets take full damage.
                if (unit is Minion { IsLaneMinion: true })
                {
                    damage *= minionRatio;
                }

                ApplyDamage(ai, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, ai);

                var tar = new EffectEmitter("Garen", "garen_base_e_tar.troy", owner, unit, unit,
                    boneName: "", flags: FXFlags.BindDirection, lifetime: 1f);
                SpecialEffectService.SpawnFx([tar], owner.NetId);
            }

            // Garen moves 20% slower while passing through (touching) minions/monsters during the
            // spin. Both lane minions and jungle monsters are represented by the Minion class.
            foreach (var unit in Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.GetUnitsInArea(owner, owner.Position3D,
                owner.CollisionRadius + 60, SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral))
            {
                if (unit == owner || unit.Stats.IsDead) continue;
                if (unit is Minion && !ApiFunctionManager.IsWard(unit))
                {
                    touchingMinionOrMonster = true;
                    break;
                }
            }

            slowedByMinion = touchingMinionOrMonster;
        }
    }
}
