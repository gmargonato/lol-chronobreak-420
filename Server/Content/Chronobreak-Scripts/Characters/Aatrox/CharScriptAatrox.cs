#nullable enable
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore;
using GameServerLib.Services;

// Aatrox, patch 4.20 ("Darkin Blade" kit).
// Numbers come from Riot's 4.20.1 data unless marked "tunable" (not in Riot's data files).
namespace Aatrox
{
    internal sealed class State
    {
        internal float Blood;              // Blood Well contents (mirrored into the PAR bar)
        internal float NextDecay;          // next Blood Well tick in seconds
        internal float ReviveReadyTime;    // seconds; passive revive available when GameTime >= this
        internal int AttackCount;          // W: counts basic attacks, every 3rd procs
        internal bool BloodPrice;          // W toggled to Blood Price (damage) instead of Blood Thirst (heal)
        internal readonly HashSet<uint> EHits = new(); // E: units already hit by the current cast
    }

    internal static class Kit
    {
        // Passive tuning (Patch 4.20)
        internal const float DecayDelay = 5f;
        internal const float ReviveDuration = 3f;
        // The level-based cooldown was introduced after the 4.20 client.
        internal const float ReviveCooldown = 225f;

        // Patch 3.13–4.20: 30 / 35 / 40 / 45 / 50 / 55% max attack speed at levels 1 / 4 / 7 / 10 / 13 / 16.
        internal static float MaxAttackSpeed(int level) => 0.30f + 0.05f * ((System.Math.Clamp(level, 1, 18) - 1) / 3);

        internal static void Decay(State state, float max, float now)
        {
            if (state.Blood <= 0 || now < state.NextDecay) return;
            float ticks = 1 + System.MathF.Floor(now - state.NextDecay);
            state.Blood = System.Math.Max(0, state.Blood - max * 0.02f * ticks);
            state.NextDecay += ticks;
        }

        internal static float ReviveHealing(float stored, float capacity) => stored + capacity * 0.35f;

        internal static bool ShouldRevive(float health, bool dead, DamageSource source, float now, float readyAt) =>
            !dead && health <= 0 && source != DamageSource.DAMAGE_SOURCE_INTERNALRAW && now >= readyAt;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AttackableUnit, State> States = new();

        internal static State For(AttackableUnit unit) => States.GetValue(unit, _ => new State());

        internal static float Now => Time.GameTime / 1000f;

        private static readonly log4net.ILog Trace = log4net.LogManager.GetLogger("Chronobreak.GameServer.BotTrace");

        // Aatrox sometimes ends up invisible on the player's screen. Record what the server knows around each leap.
        internal static void TraceQ(ObjAIBase owner, string phase, Vector3 target, bool? landed = null)
        {
            if (!Chronobreak.GameServer.Game.Config.LogInPackets) return;
            var move = owner.MovementParameters;
            var enemy = owner.Team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER;
            Trace.Info($"AATROXQ {Now:0.000} {phase} pos {owner.Position} dashEnd {move?.FollowPosition.ToString() ?? "none"} " +
                $"distance {Vector2.Distance(owner.Position, target.ToVector2()):0} speed {move?.PathSpeedOverride ?? 0:0} " +
                $"landed {landed?.ToString() ?? "-"} dead {owner.Stats.IsDead} status {owner.Status} " +
                $"noRender {owner.Status.HasFlag(StatusFlags.NoRender)} enemyVisible {owner.IsVisibleByTeam(enemy)} " +
                $"model {owner.Model} skin {owner.SkinID}");
        }

        internal static string Skin(AttackableUnit unit) => GetSkinID(unit) switch
        {
            1 => "Skin01", 2 => "Skin02", _ => "Base"
        };

        internal static float BonusAD(ObjAIBase owner) => GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);

        internal static void EnterCombat(AttackableUnit owner) => For(owner).NextDecay = Now + DecayDelay;

        internal static void AddBlood(ObjAIBase owner, float amount)
        {
            var s = For(owner);
            s.Blood = System.Math.Clamp(s.Blood + amount, 0, owner.Stats.ManaPoints.Total);
            owner.Stats.CurrentMana = s.Blood;
        }

        /// Pays a health cost (never lethal) and stores it in the Blood Well.
        internal static void PayHealth(ObjAIBase owner, float amount)
        {
            amount = System.Math.Min(amount, owner.Stats.CurrentHealth - 1);
            if (amount <= 0) return;
            // A negative heal is the server's health-cost path (Mundo, Mordekaiser). Unlike damage,
            // it has no attacker, so allied turrets don't treat it as Aatrox attacking an ally.
            IncHealth(owner, -amount, owner);
            AddBlood(owner, amount);
            var state = For(owner);
            state.NextDecay = System.Math.Max(state.NextDecay, Now + 1.5f);
        }

        /// Spawns a cosmetic target missile returning from source back to Aatrox (used by AatroxWHeal and AatroxRHeal).
        internal static void LaunchReturnMissile(ObjAIBase owner, AttackableUnit source, int extraSlot, int level)
        {
            Vector3 start = GetUnitPosition(source);
            Vector3 end = GetUnitPosition(owner);
            if (Vector2.DistanceSquared(start.ToVector2(), end.ToVector2()) < 1f) return;
            var visual = owner.Spells.Extra[extraSlot];
            if (visual == null) return;
            var info = new CastInfo
            {
                NetId = Chronobreak.GameServer.NetworkId.GetNetId(),
                Spell = visual, SpellLevel = level, Caster = owner, SpellChainOwner = owner,
                IsOverrideCastPosition = true, SpellCastLaunchPosition = start,
                TargetPosition = end, TargetPositionEnd = end,
                Targets = [new CastTarget(owner, HitResult.HIT_Normal)]
            };
            var missile = new SpellTargetMissile(visual, info, 0);
            info.Missile = missile;
            ApiHandlers.AddGameObject(missile);
        }

        /// Spawns a particle. "{skin}" in the name is replaced with Base/Skin01/Skin02.
        internal static EffectEmitter Fx(ObjAIBase owner, string effect, AttackableUnit? bindTo = null,
            Vector2? at = null, float lifetime = 1f, string bone = "")
        {
            effect = effect.Replace("{skin}", Skin(owner));
            EffectEmitter fx = bindTo is not null
                ? new EffectEmitter("Aatrox", effect, owner, bindTo, bindTo, boneName: bone, lifetime: lifetime, flags: FXFlags.BindDirection)
                : new EffectEmitter("Aatrox", effect, owner, position: at ?? owner.Position, lifetime: lifetime, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([fx], owner.NetId);
            return fx;
        }

        internal const SpellDataFlags Enemies = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
            | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
    }
}

namespace CharScripts
{
    public class CharScriptAatrox : CharScript
    {
        private bool alternateUltimateAttack;
        private EffectEmitter? weapon;
        private EffectEmitter? glow;
        private string? weaponName;
        private EffectEmitter? leftHand, rightHand;
        private string? readyStance;

        private void UpdateReadyEffects(string? stance)
        {
            if (stance == readyStance) return;
            leftHand?.SetToRemove();
            rightHand?.SetToRemove();
            leftHand = rightHand = null;
            readyStance = stance;
            if (stance == null) return;
            string effect = "Aatrox_{skin}_W_Buff_" + stance + ".troy";
            leftHand = Aatrox.Kit.Fx(owner, effect, owner, lifetime: 25000f, bone: "L_Hand");
            rightHand = Aatrox.Kit.Fx(owner, effect, owner, lifetime: 25000f, bone: "R_Hand");
        }

        private void UpdateWeapon(string? name)
        {
            if (weaponName == name) return;
            weapon?.SetToRemove();
            glow?.SetToRemove();
            weapon = glow = null;
            weaponName = name;
            if (name == null) return;
            weapon = Aatrox.Kit.Fx(owner, "Aatrox_{skin}_W_" + name + ".troy", owner, lifetime: 25000f, bone: "Weapon");
            if (name.StartsWith("WeaponLife"))
                glow = Aatrox.Kit.Fx(owner, "Aatrox_{skin}_W_weaponlife_glow.troy", owner, lifetime: 25000f, bone: "Weapon");
        }

        public override void OnActivate()
        {
            var s = Aatrox.Kit.For(owner);
            s.Blood = s.ReviveReadyTime = 0;
            s.AttackCount = 0;
            s.BloodPrice = false;
            owner.Stats.CurrentMana = 0;
            s.NextDecay = 0;
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            UpdateWeapon(null);
            UpdateReadyEffects(null);
            SpellBuffRemove(owner, nameof(Buffs.AatroxWONHLifeBuff), owner, 0);
            SpellBuffRemove(owner, nameof(Buffs.AatroxWONHPowerBuff), owner, 0);
        }

        public override void OnResurrect()
        {
            Aatrox.Kit.For(owner).Blood = 0;
            owner.Stats.CurrentMana = 0;
        }

        public override void OnUpdateActions()
        {
            var s = Aatrox.Kit.For(owner);
            float now = Aatrox.Kit.Now;
            float max = owner.Stats.ManaPoints.Total;
            if (!owner.Stats.IsDead && !HasBuff(owner, nameof(Buffs.AatroxPassiveDeath)))
            {
                Aatrox.Kit.Decay(s, max, now);
                if (now >= s.ReviveReadyTime && !HasBuff(owner, nameof(Buffs.AatroxPassiveReady)))
                    AddBuff(owner, owner, new Buffs.AatroxPassiveReady(), 1, 1, 25000f,
                        BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true);
            }
            // The server adds to the bar on level-up like mana; the well is authoritative.
            s.Blood = System.Math.Min(s.Blood, max);
            owner.Stats.CurrentMana = s.Blood;

            // W: once learned, keep the buff (glow + icon) that matches the current stance.
            int wLevel = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (!owner.Stats.IsDead && wLevel > 0)
            {
                UpdateWeapon((s.BloodPrice ? "WeaponPower" : "WeaponLife") + (HasBuff(owner, "AatroxR") ? "R" : ""));
                bool ready = s.AttackCount == 2;
                UpdateReadyEffects(ready ? (s.BloodPrice ? "Power" : "Life") : null);
                if (ready)
                {
                    string wantReady = s.BloodPrice ? nameof(Buffs.AatroxWONHPowerBuff) : nameof(Buffs.AatroxWONHLifeBuff);
                    string dropReady = s.BloodPrice ? nameof(Buffs.AatroxWONHLifeBuff) : nameof(Buffs.AatroxWONHPowerBuff);
                    if (HasBuff(owner, dropReady)) SpellBuffRemove(owner, dropReady, owner, 0);
                    if (!HasBuff(owner, wantReady))
                    {
                        if (s.BloodPrice)
                            AddBuff(owner, owner, new Buffs.AatroxWONHPowerBuff(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                        else
                            AddBuff(owner, owner, new Buffs.AatroxWONHLifeBuff(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                    }
                }
                else
                {
                    if (HasBuff(owner, nameof(Buffs.AatroxWONHLifeBuff))) SpellBuffRemove(owner, nameof(Buffs.AatroxWONHLifeBuff), owner, 0);
                    if (HasBuff(owner, nameof(Buffs.AatroxWONHPowerBuff))) SpellBuffRemove(owner, nameof(Buffs.AatroxWONHPowerBuff), owner, 0);
                }

                string want = s.BloodPrice ? nameof(Buffs.AatroxWPower) : nameof(Buffs.AatroxWLife);
                if (!HasBuff(owner, want))
                {
                    if (s.BloodPrice)
                        AddBuff(owner, owner, new Buffs.AatroxWPower(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                    else
                        AddBuff(owner, owner, new Buffs.AatroxWLife(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }

            // Dynamic spell tooltips
            float bonusAD = Aatrox.Kit.BonusAD(owner);
            int wRank = System.Math.Clamp(wLevel, 1, 5) - 1;
            SetSpellToolTipVar(Aatrox.Kit.MaxAttackSpeed(GetLevel(owner)) * 100f, 2, 0, SpellSlotType.PassiveSpellSlot, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(owner.Stats.CurrentHealth * 0.10f, 3, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(15f + 8.75f * wRank + 0.25f * bonusAD, 4, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar((ThirstHeal[wRank] + 0.25f * bonusAD) * 3f, 5, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(owner.Stats.CurrentHealth * 0.05f, 3, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnUpdateStats()
        {
            var s = Aatrox.Kit.For(owner);
            float max = owner.Stats.ManaPoints.Total;
            if (max > 0)
            {
                IncPercentAttackSpeedMod(owner, Aatrox.Kit.MaxAttackSpeed(GetLevel(owner)) * (s.Blood / max));
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            Aatrox.Kit.EnterCombat(owner);
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            Aatrox.Kit.EnterCombat(owner);
            // Chronobreak publishes this after shields and HP loss, before its death check.
            // A shield or Guardian Angel that saved us has already left positive health.
            var s = Aatrox.Kit.For(owner);
            float now = Aatrox.Kit.Now;
            if (!Aatrox.Kit.ShouldRevive(owner.Stats.CurrentHealth, owner.Stats.IsDead, damageSource, now, s.ReviveReadyTime)
                || HasBuff(owner, nameof(Buffs.AatroxPassiveDeath))) return;

            s.ReviveReadyTime = now + Aatrox.Kit.ReviveCooldown;
            float heal = Aatrox.Kit.ReviveHealing(s.Blood, owner.Stats.ManaPoints.Total);
            IncHealth(owner, 1f, owner);
            SpellBuffRemove(owner, nameof(Buffs.AatroxPassiveReady), owner, 0);
            AddBuff(owner, owner, new Buffs.AatroxPassiveDeath(heal, s.Blood), 1, 1, Aatrox.Kit.ReviveDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true);
            AddBuff(owner, owner, new Buffs.AatroxPassiveActivate(), 1, 1, Aatrox.Kit.ReviveCooldown,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true);
            ApiHandlers.PacketNotifier.NotifyCHAR_SetCooldown(owner, (int)SpellSlotType.PassiveSpellSlot,
                Aatrox.Kit.ReviveCooldown, Aatrox.Kit.ReviveCooldown);
        }

        // W: every third basic attack heals (Blood Thirst) or deals bonus damage (Blood Price).
        private static readonly float[] ThirstHeal = { 20, 25, 30, 35, 40 };
        private static readonly float[] PriceDamage = { 60, 95, 130, 165, 200 };
        public override void OnPreAttack(AttackableUnit target)
        {
            // The engine picks a fresh basic attack before this callback. Keep critical attacks intact.
            if (owner.IsNextAutoCrit) return;
            var s = Aatrox.Kit.For(owner);
            bool ultimate = HasBuff(owner, "AatroxR");
            if (s.AttackCount == 2 && s.BloodPrice)
                owner.SetAutoAttackSpell((int)SpellSlotType.BasicAttackNormalSlots + (ultimate ? 5 : 2), false);
            else if (ultimate)
            {
                owner.SetAutoAttackSpell((int)SpellSlotType.BasicAttackNormalSlots + (alternateUltimateAttack ? 4 : 3), false);
                alternateUltimateAttack = !alternateUltimateAttack;
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            Aatrox.Kit.EnterCombat(owner);
            if (target is BaseTurret or ObjBuilding) return;
            int level = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (level <= 0) return;
            var s = Aatrox.Kit.For(owner);
            s.AttackCount++;
            if (s.AttackCount < 3) return;
            s.AttackCount = 0;
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            float bonusAD = Aatrox.Kit.BonusAD(owner);
            if (s.BloodPrice)
            {
                Aatrox.Kit.PayHealth(owner, 15f + 8.75f * rank + 0.25f * bonusAD);
                // Blood Price is a separate hit and must not multiply on a basic attack crit.
                ApplyDamage(owner, target, PriceDamage[rank] + bonusAD, DamageType.DAMAGE_TYPE_PHYSICAL,
                    DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, true, owner);
                Aatrox.Kit.Fx(owner, "Aatrox_{skin}_W_Active_Hit_Power.troy", target);
            }
            else
            {
                float heal = ThirstHeal[rank] + 0.25f * bonusAD;
                // Patch 4.20: increased by 200% (tripled) when below 50% Health.
                if (owner.Stats.CurrentHealth <= owner.Stats.HealthPoints.Total * 0.5f) heal *= 3f;
                IncHealth(owner, heal, owner);
                Aatrox.Kit.Fx(owner, "Aatrox_{skin}_W_Active_Hit_Life.troy", target);
                Aatrox.Kit.Fx(owner, "Aatrox_{skin}_W_Life_Self.troy", owner);
                Aatrox.Kit.LaunchReturnMissile(owner, target, 2, level);
            }
        }
    }
}

namespace Buffs
{
    public class AatroxPassiveReady : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxPassiveReady", BuffTextureName = "Aatrox_Passive.dds",
            NonDispellable = true, PersistsThroughDeath = true
        };
    }

    public class AatroxPassiveActivate : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxPassiveActivate", BuffTextureName = "Aatrox_Passive_Cooldown.dds",
            NonDispellable = true, PersistsThroughDeath = true
        };
    }

    public class AatroxPassiveDeath : BuffScript
    {
        private readonly float totalHeal;
        private readonly float stored;
        private float healed;
        private EffectEmitter? fx;
        public AatroxPassiveDeath(float totalHeal = 0, float stored = 0)
        {
            this.totalHeal = totalHeal;
            this.stored = stored;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxPassiveDeath",
            BuffTextureName = "Aatrox_Passive.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            Buff.SetStatusEffect(StatusFlags.Targetable | StatusFlags.CanAttack | StatusFlags.CanCast | StatusFlags.CanMove, false);
            Buff.SetStatusEffect(StatusFlags.Invulnerable, true);
            owner.StopMovement();
            if (owner is ObjAIBase unit && unit.IsAttacking) unit.CancelAutoAttack(true, true);
            owner.PlayAnimation("Passive_Death", 3f);
            fx = Aatrox.Kit.Fx((ObjAIBase)owner, "Aatrox_{skin}_Passive_Death_Activate.troy", owner, lifetime: Aatrox.Kit.ReviveDuration);
        }

        internal static float Progress(float elapsed) =>
            System.Math.Clamp(System.MathF.Floor(elapsed * 2f) / 6f, 0f, 1f);

        public override void OnUpdateActions() => ApplyProgress(Progress(lifeTime));

        private void ApplyProgress(float progress)
        {
            var state = Aatrox.Kit.For(owner);
            state.Blood = stored * (1f - progress);
            owner.Stats.CurrentMana = state.Blood;
            float due = totalHeal * progress - healed;
            if (due <= 0 || owner.Stats.IsDead) return;
            healed += due;
            IncHealth(owner, due, owner);
        }

        public override void OnDeactivate(bool expired)
        {
            if (expired) ApplyProgress(1f); // The server skips the final update on expiration.
            fx?.SetToRemove();
            if (!owner.Stats.IsDead)
                Aatrox.Kit.Fx((ObjAIBase)owner, "Aatrox_{skin}_Passive_Death_End.troy", owner);
        }
    }
}
