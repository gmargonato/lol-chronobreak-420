// Patch 4.20 Gold Standard — Twisted Fate
// Passive: Loaded Dice (1-6 bonus gold on unit kill, weighted toward 6)
// Q: Wild Cards (3 cards in cone, 60/110/160/210/260 + 65% AP magic damage)
// W: Pick a Card (Blue: 40/60/80/100/120 + 100% AD + 50% AP & 50/75/100/125/150 Mana;
//                 Red: 30/45/60/75/90 + 100% AD + 50% AP AoE & 30-50% 2.5s slow;
//                 Gold: 15/22.5/30/37.5/45 + 100% AD + 50% AP & 1/1.25/1.5/1.75/2s stun)
// E: Stacked Deck (+10/15/20/25/30% AS; every 4th AA deals 55/80/105/130/155 + 50% AP bonus magic damage)
// R: Destiny (reveal all enemy champions 6/8/10s, 60s CD) + Gate (1.5s channel, global teleport [CUSTOM])
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public static class TwistedFateKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public enum CardType { None = 0, Blue = 1, Red = 2, Gold = 3 }

        public sealed class State
        {
            public CardType CyclingCard = CardType.None;
            public CardType LockedCard = CardType.None;
            public int StackCount;
            public bool DestinyActive;
            public float DestinyStartTime;
            public readonly HashSet<uint> WildCardHits = new();
        }

        private static readonly Dictionary<uint, State> States = new();

        static TwistedFateKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => States.Remove(c.NetId);
        }

        public static State For(ObjAIBase unit)
        {
            if (!States.TryGetValue(unit.NetId, out var s))
            {
                s = new State();
                States[unit.NetId] = s;
            }
            return s;
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void LockCard(ObjAIBase tf, CardType card)
        {
            var st = For(tf);
            SpellBuffRemove(tf, nameof(Buffs.PickACard), tf, 0);
            st.CyclingCard = CardType.None;
            st.LockedCard = card;

            int wRank = Math.Clamp(tf.Spells.W.Level, 1, 5);
            int extraSlot = card switch
            {
                CardType.Blue => 0, // ExtraSpell1 = BlueCardAttack
                CardType.Red => 1,  // ExtraSpell2 = RedCardAttack
                _ => 2,             // ExtraSpell3 = GoldCardAttack
            };

            SetSpell(tf, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(PickACard));
            SealSpellSlot(1, SpellSlotType.SpellSlots, tf, true, SpellbookType.SPELLBOOK_CHAMPION);
            OverrideAutoAttack(extraSlot, SpellSlotType.ExtraSlots, tf, wRank, false);

            BuffScript preBuff = card switch
            {
                CardType.Blue => new Buffs.BlueCardPreAttack(),
                CardType.Red => new Buffs.RedCardPreAttack(),
                _ => new Buffs.GoldCardPreAttack(),
            };
            AddBuff(tf, tf, preBuff, 1, 1, 6f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        private static readonly float[] StackBonusDamage = { 55f, 80f, 105f, 130f, 155f };

        public static void ProcessStackedDeck(ObjAIBase tf, AttackableUnit target)
        {
            int eRank = tf.Spells.E.Level;
            if (eRank <= 0 || target == null) return;

            var st = For(tf);
            if (st.StackCount >= 3)
            {
                if (!IsBuilding(target) && !target.Stats.IsDead)
                {
                    st.StackCount = 0;
                    SpellBuffRemove(tf, nameof(Buffs.CardmasterStackParticle), tf, 0);
                    SpellBuffRemove(tf, nameof(Buffs.CardmasterStack), tf, 0);

                    float bonus = StackBonusDamage[Math.Clamp(eRank, 1, 5) - 1] + 0.50f * GetFlatMagicDamageMod(tf);
                    ApplyDamage(tf, target, bonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                        1, 0, 0, false, true, tf);
                    Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(out _, out _, "CardmasterStackAttack_tar.troy", default, tf.Team, 10, 0,
                        TeamId.TEAM_UNKNOWN, default, tf, false, target, default, default, target, default, default, true, false, false, false, false);
                }
            }
            else
            {
                st.StackCount++;
                if (st.StackCount >= 3)
                {
                    SpellBuffRemove(tf, nameof(Buffs.CardmasterStack), tf, 0);
                    AddBuff(tf, tf, new Buffs.CardmasterStackParticle(), 1, 1, 25000f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
                else
                {
                    AddBuff(tf, tf, new Buffs.CardmasterStack(), 3, 1, 25000f,
                        BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
                }
            }
        }

        public static void ApplyCardHit(ObjAIBase tf, AttackableUnit target, CardType card)
        {
            int rank = Math.Clamp(tf.Spells.W.Level, 1, 5);
            float ad = GetTotalAttackDamage(tf);
            float ap = GetFlatMagicDamageMod(tf);

            if (card == CardType.Blue)
            {
                float[] baseDmg = { 40f, 60f, 80f, 100f, 120f };
                float[] manaRestore = { 50f, 75f, 100f, 125f, 150f };
                float dmg = baseDmg[rank - 1] + ad + 0.50f * ap;

                BreakSpellShields(target);
                DealCardHit(tf, target, dmg);
                IncPAR(tf, manaRestore[rank - 1], PrimaryAbilityResourceType.MANA);
                SpellEffectCreate(out _, out _, "PickaCard_blue_tar.troy", default, tf.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, tf, false, target, default, default, target, default, default, true, false, false, false, false);
            }
            else if (card == CardType.Red)
            {
                float[] baseDmg = { 30f, 45f, 60f, 75f, 90f };
                float[] slowPct = { 0.30f, 0.35f, 0.40f, 0.45f, 0.50f };
                float dmg = baseDmg[rank - 1] + ad + 0.50f * ap;
                Vector3 impactPos = GetUnitPosition(target);

                SpellEffectCreate(out _, out _, "PickaCard_red_tar.troy", default, tf.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, tf, false, target, default, impactPos, target, default, impactPos, true, false, false, false, false);
                // The card itself hits its target; the splash hits everyone else around it.
                BreakSpellShields(target);
                DealCardHit(tf, target, dmg);
                SlowByRedCard(tf, target, slowPct[rank - 1]);
                foreach (AttackableUnit unit in GetUnitsInArea(tf, impactPos, 300f, Enemies, default, true).ToList())
                {
                    if (unit == target || unit.Stats.IsDead || ApiFunctionManager.IsWard(unit)) continue;
                    BreakSpellShields(unit);
                    ApplyDamage(tf, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, true, tf);
                    SlowByRedCard(tf, unit, slowPct[rank - 1]);
                }
            }
            else if (card == CardType.Gold)
            {
                float[] baseDmg = { 15f, 22.5f, 30f, 37.5f, 45f };
                float[] stunDur = { 1.0f, 1.25f, 1.5f, 1.75f, 2.0f };
                float dmg = baseDmg[rank - 1] + ad + 0.50f * ap;

                BreakSpellShields(target);
                DealCardHit(tf, target, dmg);
                SpellEffectCreate(out _, out _, "PickaCard_yellow_tar.troy", default, tf.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, tf, false, target, default, default, target, default, default, true, false, false, false, false);
                if (!target.Stats.IsDead && !IsBuilding(target))
                {
                    AddBuff(tf, target, new Buffs.GoldCardStun(), 1, 1, stunDur[rank - 1],
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
            }
        }

        // A card is an attack, so it applies on-hit effects (Stacked Deck included) but cannot crit.
        private static void DealCardHit(ObjAIBase tf, AttackableUnit target, float damage) =>
            ApplyDamage(tf, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                1, 0, 0, false, true, tf);

        private static void SlowByRedCard(ObjAIBase tf, AttackableUnit target, float slowPct)
        {
            if (target.Stats.IsDead || IsBuilding(target)) return;
            AddBuff(tf, target, new Buffs.CardmasterSlow(-slowPct), 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }

        // R is global [CUSTOM]. The client's own data still says 5500, and it draws that circle on the minimap.
        public static void ShowGlobalRange(ObjAIBase tf)
        {
            if (tf is Champion player)
            {
                ApiFunctionManager.SetClientCastRange(player, 3, 25000);
            }
        }

        public static void RestoreDestinySlot(ObjAIBase tf)
        {
            var st = For(tf);
            st.DestinyActive = false;
            if (tf.Spells.R.SpellName != nameof(Destiny))
            {
                SetSpell(tf, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Destiny));
                ShowGlobalRange(tf);
            }
            // Destiny's cooldown runs from its cast, not from the slot going back to it.
            float baseCd = tf.Spells.R.Cooldown;
            float elapsed = GetTime() - st.DestinyStartTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, tf, false);
        }
    }

    // ---------------- Q: Wild Cards ----------------
    public class WildCards : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "SealFateMissile", Fan: 28, Launch: 30);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var st = TwistedFateKit.For(owner);
            st.WildCardHits.Clear();

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1f) dir = owner.Direction;
            dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);
            FaceDirection(owner, start + dir * 1450f);

            // ExtraSpell7 (slot 6) = SealFateMissile
            float[] angles = { -28f, 0f, 28f };
            foreach (float ang in angles)
            {
                Vector3 end = start + RotateY(dir, ang) * 1450f;
                SpellCast(owner, default, end, end, 6, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
            }
        }

        private static Vector3 RotateY(Vector3 v, float degrees)
        {
            float rad = degrees * (MathF.PI / 180f);
            float c = MathF.Cos(rad);
            float s = MathF.Sin(rad);
            return new Vector3(v.X * c - v.Z * s, 0f, v.X * s + v.Z * c);
        }
    }

    public class SealFateMissile : SpellScript
    {
        private static readonly float[] BaseDamage = { 60f, 110f, 160f, 210f, 260f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || ApiFunctionManager.IsWard(target)) return;
            var st = TwistedFateKit.For(owner);
            if (!st.WildCardHits.Add(target.NetId)) return;

            int rank = Math.Clamp(level, 1, 5);
            float damage = BaseDamage[rank - 1] + 0.65f * GetFlatMagicDamageMod(owner);
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, true, owner);
            SpellEffectCreate(out _, out _, "CardmasterBasicAttack_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // ---------------- W: Pick a Card ----------------
    public class PickACard : SpellScript
    {
        private const Chronobreak.GameServer.Scripting.CSharp.BotIntent Card =
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // It is whatever card it would draw.
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => BotCard() switch
        {
            2 => Card | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC,
            1 => Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC,
            _ => Card,
        };
        // Red for a wave and blue for mana pay for themselves.
        public override bool? BotWantsCast(AttackableUnit target) =>
            target.Team != owner.Team && target is not Champion && BotCard() == 1
            || target.Team != owner.Team && BotCard() == 0 && owner.Stats.CurrentMana < owner.Stats.ManaPoints.Total * 0.3f ? true : null;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            var st = TwistedFateKit.For(owner);
            // Random initial card (Blue, Red, or Gold)
            int startIdx = owner.IsBot ? BotCard() : (int)(RandomChance() * 3f);
            TwistedFateKit.CardType initial = startIdx switch
            {
                0 => TwistedFateKit.CardType.Blue,
                1 => TwistedFateKit.CardType.Red,
                _ => TwistedFateKit.CardType.Gold,
            };
            st.CyclingCard = initial;
            st.LockedCard = TwistedFateKit.CardType.None;

            AddBuff(owner, owner, new Buffs.PickACard(initial), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTimeVer2(0.05f, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }

        // A bot can't time the shuffle, so it draws the card it wants:
        // Gold (2) for fights/ganks, Red (1) for multi-minion wave clear, Blue (0) when low mana.
        private int BotCard()
        {
            float manaRatio = owner.Stats.ManaPoints.Total > 0 ? owner.Stats.CurrentMana / owner.Stats.ManaPoints.Total : 1f;
            if (manaRatio < 0.30f) return 0; // Blue card to restore mana
            bool fighting = GetUnitsInArea(owner, owner.Position3D, 1400f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any(u => !u.Stats.IsDead);
            if (fighting) return 2; // Gold card stun
            int minions = GetUnitsInArea(owner, owner.Position3D, 700f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectMinions, default, true).Count(u => !u.Stats.IsDead);
            if (minions >= 3 && manaRatio >= 0.40f) return 1; // Red card AoE wave clear
            return 0; // Blue card sustain
        }
    }

    public class BlueCardLock : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override bool? BotWantsRecast(AttackableUnit? target) =>
            owner.Stats.ManaPoints.Total > 0 && owner.Stats.CurrentMana / owner.Stats.ManaPoints.Total < 0.35f;
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => TwistedFateKit.LockCard(owner, TwistedFateKit.CardType.Blue);
    }

    public class RedCardLock : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => TwistedFateKit.LockCard(owner, TwistedFateKit.CardType.Red);
    }

    public class GoldCardLock : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel;
        public override bool? BotWantsRecast(AttackableUnit? target) => target is Champion;
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => TwistedFateKit.LockCard(owner, TwistedFateKit.CardType.Gold);
    }

    public class BlueCardAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target != null && !target.Stats.IsDead)
            {
                TwistedFateKit.ApplyCardHit(owner, target, TwistedFateKit.CardType.Blue);
            }
        }
    }

    public class RedCardAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target != null && !target.Stats.IsDead)
            {
                TwistedFateKit.ApplyCardHit(owner, target, TwistedFateKit.CardType.Red);
            }
        }
    }

    public class GoldCardAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target != null && !target.Stats.IsDead)
            {
                TwistedFateKit.ApplyCardHit(owner, target, TwistedFateKit.CardType.Gold);
            }
        }
    }

    public class BlueCardPreAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RedCardPreAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class GoldCardPreAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- E: Stacked Deck ----------------
    public class CardmasterStack : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override bool? BotWantsCast(AttackableUnit target) => false; // passive

        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Destiny & Gate ----------------
    public class Destiny : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Vision | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Relocate;
        public override bool BotUsesRecast => false;
        private static readonly float[] RevealDuration = { 6f, 8f, 10f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            float duration = RevealDuration[rank - 1];
            var st = TwistedFateKit.For(owner);
            st.DestinyActive = true;
            st.DestinyStartTime = GetTime();

            AddBuff(owner, owner, new Buffs.Destiny(), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Reveal all enemy champions globally (including stealthed)
            foreach (Champion enemy in GetChampions(GetEnemyTeam(owner.Team), default, true))
            {
                if (enemy.Stats.IsDead) continue;
                AddBuff(owner, enemy, new Buffs.Destiny_marker(), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Gate));
            TwistedFateKit.ShowGlobalRange(owner);
            SetSlotSpellCooldownTimeVer2(0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    public class Gate : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Relocate | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override bool BotUsesRecast => false;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        private const float ChannelTime = 1.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void SelfExecute()
        {
            owner.StopMovement();
            owner.UpdateMoveOrder(OrderType.Stop);
            if (owner.IsAttacking) owner.CancelAutoAttack(true, true);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            targetPos = GetNearestPassablePosition(owner, targetPos);
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            // The slot goes back to Destiny when the channel ends, not in the middle of this cast.
            TwistedFateKit.For(owner).DestinyActive = false;
            SpellBuffRemove(owner, nameof(Buffs.Destiny), owner, 0);

            AddBuff(owner, owner, new Buffs.Gate(targetPos), 1, 1, ChannelTime,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class PickACard : BuffScript
    {
        private Spells.TwistedFateKit.CardType current;
        private float lastSwap;
        private EffectEmitter cardFx;

        public PickACard(Spells.TwistedFateKit.CardType initial = Spells.TwistedFateKit.CardType.Blue)
        {
            current = initial;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PickACard",
            BuffTextureName = "Cardmaster_FatesGambit.dds",
        };

        public override void OnActivate()
        {
            lastSwap = GetTime();
            ApplyCardVisualAndSpell(current);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase tf || owner.Stats.IsDead) return;
            float now = GetTime();
            if (now - lastSwap >= 0.515f)
            {
                if (tf.IsBot)
                {
                    Spells.TwistedFateKit.LockCard(tf, current);
                    return;
                }
                lastSwap = now;
                current = current switch
                {
                    Spells.TwistedFateKit.CardType.Blue => Spells.TwistedFateKit.CardType.Red,
                    Spells.TwistedFateKit.CardType.Red => Spells.TwistedFateKit.CardType.Gold,
                    _ => Spells.TwistedFateKit.CardType.Blue,
                };
                Spells.TwistedFateKit.For(tf).CyclingCard = current;
                ApplyCardVisualAndSpell(current);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(cardFx);
            cardFx = null;
            // Also when death ends the shuffle; a locked card leaves the slot to its pre-attack buff.
            if (owner is ObjAIBase tf && Spells.TwistedFateKit.For(tf).LockedCard == Spells.TwistedFateKit.CardType.None)
            {
                Spells.TwistedFateKit.For(tf).CyclingCard = Spells.TwistedFateKit.CardType.None;
                SetSpell(tf, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.PickACard));
                float cd = 6f * (1f + GetPercentCooldownMod(tf));
                SetSlotSpellCooldownTimeVer2(cd, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, tf, false);
            }
        }

        private void ApplyCardVisualAndSpell(Spells.TwistedFateKit.CardType card)
        {
            if (owner is not ObjAIBase tf) return;
            SpellEffectRemove(cardFx);
            cardFx = null;

            string spellName = card switch
            {
                Spells.TwistedFateKit.CardType.Blue => nameof(Spells.BlueCardLock),
                Spells.TwistedFateKit.CardType.Red => nameof(Spells.RedCardLock),
                _ => nameof(Spells.GoldCardLock),
            };
            string fxName = card switch
            {
                Spells.TwistedFateKit.CardType.Blue => "TwistedFate_Base_W_BlueCard.troy",
                Spells.TwistedFateKit.CardType.Red => "TwistedFate_Base_W_RedCard.troy",
                _ => "TwistedFate_Base_W_GoldCard.troy",
            };

            SetSpell(tf, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, spellName);
            SpellEffectCreate(out cardFx, out _, fxName, default, tf.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, tf, false, tf, default, default, tf, default, default, false, false, false, false, false);
        }
    }

    // The client shows the chosen card by itself. The TwistedFate_Base_W effects are the shuffle: all three cards.
    public abstract class CardPreAttackBase : BuffScript
    {
        public override void OnLaunchAttack(AttackableUnit target)
        {
            if (owner is ObjAIBase tf)
            {
                Spells.TwistedFateKit.For(tf).LockedCard = Spells.TwistedFateKit.CardType.None;
                RemoveOverrideAutoAttack(tf, false);
            }
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase tf)
            {
                Spells.TwistedFateKit.For(tf).LockedCard = Spells.TwistedFateKit.CardType.None;
                RemoveOverrideAutoAttack(tf, false);
                SealSpellSlot(1, SpellSlotType.SpellSlots, tf, false, SpellbookType.SPELLBOOK_CHAMPION);
                float cd = 6f * (1f + GetPercentCooldownMod(tf));
                SetSlotSpellCooldownTimeVer2(cd, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, tf, false);
            }
        }
    }

    public class BlueCardPreAttack : CardPreAttackBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlueCardPreAttack",
            BuffTextureName = "Cardmaster_blue.dds",
        };
    }

    public class RedCardPreAttack : CardPreAttackBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RedCardPreAttack",
            BuffTextureName = "Cardmaster_red.dds",
        };
    }

    public class GoldCardPreAttack : CardPreAttackBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GoldCardPreAttack",
            BuffTextureName = "Cardmaster_gold.dds",
        };
    }

    public class CardmasterSlow : BuffScript
    {
        private readonly float slow;

        public CardmasterSlow(float slow = -0.30f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "CardmasterSlow",
            BuffTextureName = "Cardmaster_red.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class GoldCardStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "LOC_Stun.troy" },
            BuffName = "Stun",
            BuffTextureName = "Cardmaster_gold.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };

        public override void OnActivate() => SetStunned(owner, true);
        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    public class CardmasterStack : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CardmasterStack",
            BuffTextureName = "Cardmaster_RapidToss.dds",
            PersistsThroughDeath = true,
        };
    }

    public class CardmasterStackParticle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Cardmaster_stackready.troy" },
            BuffName = "CardmasterStackParticle",
            BuffTextureName = "Cardmaster_RapidToss_Charging.dds",
        };
    }

    public class Destiny : BuffScript
    {
        private EffectEmitter handsFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Destiny",
            BuffTextureName = "Destiny_temp.dds",
        };

        public override void OnActivate()
        {
            // DestinyHands_cas.troy has e-life=-1 (infinite), so it must be tracked and removed on deactivate.
            SpellEffectCreate(out handsFx, out _, "DestinyHands_cas.troy", default, owner.Team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(handsFx);
            // Expiry and death alike; Gate clears the flag and restores the slot itself.
            if (owner is ObjAIBase tf && Spells.TwistedFateKit.For(tf).DestinyActive)
            {
                Spells.TwistedFateKit.RestoreDestinySlot(tf);
            }
        }
    }

    public class Destiny_marker : BuffScript
    {
        private Region bubble;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "DestinyEye.troy" },
            BuffName = "Destiny",
            BuffTextureName = "Destiny_temp.dds",
        };

        public override void OnActivate()
        {
            bubble = AddUnitPerceptionBubble(attacker.Team, 400f, owner, 10f, null, null, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null) RemovePerceptionBubble(bubble);
        }
    }

    public class Gate : BuffScript
    {
        private readonly Vector3 destination;
        private EffectEmitter castFx;
        private EffectEmitter allyDestFx;
        private EffectEmitter enemyDestFx;
        private bool cancelled;

        public Gate(Vector3 destination = default)
        {
            this.destination = destination;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Gate",
            BuffTextureName = "Cardmaster_Premonition.dds",
        };

        public override void OnActivate()
        {
            owner.StopMovement();
            if (owner is ObjAIBase ai)
            {
                ai.UpdateMoveOrder(OrderType.Stop);
                if (ai.IsAttacking) ai.CancelAutoAttack(true, true);
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, true, SpellbookType.SPELLBOOK_SUMMONER);
                SealSpellSlot(1, SpellSlotType.SpellSlots, ai, true, SpellbookType.SPELLBOOK_SUMMONER);
                SealSpellSlot(3, SpellSlotType.SpellSlots, ai, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
            // Use buff-scoped status flags only (automatically restored on deactivate, never mutates base status).
            Buff.SetStatusEffect(StatusFlags.CanMove | StatusFlags.CanAttack, false);
            SpellEffectCreate(out castFx, out _, "CardmasterTeleport.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out allyDestFx, out enemyDestFx, "GateMarker_green.troy", "GateMarker_red.troy", owner.Team, 200, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, destination, default, default, destination, false, false, false, false, false);
        }

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (type is BuffType.STUN or BuffType.SILENCE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.POLYMORPH)
            {
                cancelled = true;
                SpellBuffRemoveCurrent(owner);
            }
            return true;
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase ai)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, false, SpellbookType.SPELLBOOK_SUMMONER);
                SealSpellSlot(1, SpellSlotType.SpellSlots, ai, false, SpellbookType.SPELLBOOK_SUMMONER);
                SealSpellSlot(3, SpellSlotType.SpellSlots, ai, false, SpellbookType.SPELLBOOK_CHAMPION);
                Spells.TwistedFateKit.RestoreDestinySlot(ai);
            }
            SpellEffectRemove(castFx);
            SpellEffectRemove(allyDestFx);
            SpellEffectRemove(enemyDestFx);

            if (expired && !cancelled && !owner.Stats.IsDead)
            {
                TeleportToPosition(owner, destination);
                SpellEffectCreate(out _, out _, "CardmasterTeleportArrive.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, destination, owner, default, destination, true, false, false, false, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptTwistedFate : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [1, 0];       // W (Pick a Card) -> Q (Wild Cards); R is macro-only
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;
        private static readonly float[] StackAttackSpeed = { 0.10f, 0.15f, 0.20f, 0.25f, 0.30f };

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        private bool rangeShown;

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 3) Spells.TwistedFateKit.ShowGlobalRange(owner);
        }

        // Stacked Deck is a passive. Learning it unlocks the slot, so it is locked again.
        public override void OnUpdateActions()
        {
            if (!rangeShown && GetGameTime() >= 1f)
            {
                rangeShown = true;
                Spells.TwistedFateKit.ShowGlobalRange(owner);
            }
            if (!owner.Spells.E.Sealed)
            {
                SealSpellSlot(2, SpellSlotType.SpellSlots, owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnDeactivate() => SealSpellSlot(2, SpellSlotType.SpellSlots, owner, false, SpellbookType.SPELLBOOK_CHAMPION);

        public override void OnUpdateStats()
        {
            int eRank = owner.Spells.E.Level;
            if (eRank > 0)
            {
                IncPercentAttackSpeedMod(owner, StackAttackSpeed[Math.Clamp(eRank, 1, 5) - 1]);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            // Patch 4.20 Loaded Dice: 1-6 bonus gold, weighted toward 6 (1/3 chance for 6, 2/15 each for 1-5)
            float roll = RandomChance();
            int bonusGold = roll < (1f / 3f) ? 6 : 1 + Math.Clamp((int)(((roll - (1f / 3f)) / (2f / 3f)) * 5f), 0, 4);
            IncGold(owner, bonusGold);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            // Stacked Deck (E): every 4th AA deals bonus magic damage (does not consume on buildings)
            Spells.TwistedFateKit.ProcessStackedDeck(owner, target);
        }
    }
}
