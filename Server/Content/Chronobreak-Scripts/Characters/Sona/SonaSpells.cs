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
    // Patch 4.20 Sona (4.13 aura-zone rework) — Power Chord, Hymn of Valor, Aria of Perseverance, Song of Celerity, Crescendo.
    public class SonaPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Hymn of Valor
    public class SonaQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private const float BoltRange = 825f;
        private const float AuraRadius = 350f;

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
            int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float rBonus = rRank > 0 ? owner.Spells.R.Data.Effect2Amount[Math.Clamp(rRank, 1, 3)] : 0f;
            float auraBonusDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (10f + 10f * rank))
                + rBonus + ap * (data.Coefficient2 > 0 ? data.Coefficient2 : 0.2f);
            float auraDuration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 3f;
            float buffDuration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 5f;

            // Fire bolts at up to 2 nearest enemies (prioritize champions)
            Vector3 pos = GetUnitPosition(owner);
            var candidates = GetUnitsInArea(owner, pos, BoltRange,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true)
                .Where(u => !IsDead(u))
                .OrderByDescending(u => u is Champion ? 1 : 0)
                .ThenBy(u => DistanceBetweenObjects(owner, u))
                .Take(2)
                .ToList();

            foreach (var unit in candidates)
            {
                // The bolt is a beam that takes a moment to show: as the look of the missile it would be gone before.
                SpellEffectCreate(out _, out _, "Sona_Base_Q_Mis.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, "spine", default, owner, "weapon", default,
                    true, false, false, false, false);
                SpellCast(owner, unit, unit.Position3D, unit.Position3D, 0, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
            }

            // Sona also gets the next-AA empowerment immediately
            AddBuff(owner, owner, new Buffs.SonaQAllyBuff(auraBonusDmg), 1, 1, buffDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Create 3s ally zone aura
            AddBuff(owner, owner, new Buffs.SonaQAura(AuraRadius, auraBonusDmg, buffDuration), 1, 1, auraDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);

            Buffs.SonaPassive.OnSongCast(owner, Buffs.SonaSong.Q);
        }
    }

    // One bolt of Q. CharScriptSona puts it in the first extra slot.
    public class SonaQMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.Q.Data;
            float damage = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (40f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.5f);
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            SpellEffectCreate(out _, out _, "Sona_Base_Q_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
    }

    // W — Aria of Perseverance
    public class SonaW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        private const float HealRange = 1000f;
        private const float AuraRadius = 350f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float baseHeal = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (10f + 20f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.2f);

            int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float rBonus = rRank > 0 ? owner.Spells.R.Data.Effect3Amount[Math.Clamp(rRank, 1, 3)] : 0f;
            float shieldAmount = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (15f + 20f * rank))
                + rBonus + ap * (data.Coefficient2 > 0 ? data.Coefficient2 : 0.2f);
            float auraDuration = data.Effect7Amount[rank] > 0 ? data.Effect7Amount[rank] : 3f;

            // Heal self (scaled by missing HP: +0.5% per 1% missing HP)
            float selfMissing = 1f - Math.Clamp(GetHealthPercent(owner), 0f, 1f);
            IncHealth(owner, baseHeal * (1f + selfMissing * 0.5f), owner);
            SpellEffectCreate(out _, out _, "Sona_Base_W_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            // Heal lowest-HP-percent allied champion within 1000 range
            var ally = GetUnitsInArea(owner, GetUnitPosition(owner), HealRange,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true)
                .Where(u => !IsDead(u))
                .OrderBy(u => GetHealthPercent(u))
                .FirstOrDefault();

            if (ally != null)
            {
                float allyMissing = 1f - Math.Clamp(GetHealthPercent(ally), 0f, 1f);
                IncHealth(ally, baseHeal * (1f + allyMissing * 0.5f), owner);
                ApplyAssistMarker(owner, ally, 10f);
                SpellEffectCreate(out _, out _, "Sona_Base_W_Mis.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, ally, default, default,
                    true, false, false, false, false);
                SpellEffectCreate(out _, out _, "Sona_Base_W_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, ally, default, default, ally, default, default,
                    true, false, false, false, false);
            }

            // Shield self immediately + create 3s shield aura
            AddBuff(owner, owner, new Buffs.SonaWShield(shieldAmount), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.SonaWAura(AuraRadius, shieldAmount), 1, 1, auraDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);

            Buffs.SonaPassive.OnSongCast(owner, Buffs.SonaSong.W);
        }
    }

    // E — Song of Celerity
    public class SonaE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        // Bots: keep the mana for heals unless there is plenty.
        public override bool? BotWantsCast(AttackableUnit target) =>
            owner.Stats.CurrentMana >= owner.Stats.ManaPoints.Total * 0.6f ? null : false;

        private const float AuraRadius = 350f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);

            int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float rBonusPct = rRank > 0 ? owner.Spells.R.Data.Effect4Amount[Math.Clamp(rRank, 1, 3)] : 0f;

            float selfMs = ((data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (12f + rank)) + rBonusPct) / 100f
                + (ap / 100f) * 0.075f;
            float allyMs = ((data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (9f + rank)) + rBonusPct) / 100f
                + (ap / 100f) * 0.0375f;
            float auraDuration = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 3f;
            float allyDuration = data.Effect7Amount[rank] > 0 ? data.Effect7Amount[rank] : 1.5f;

            AddBuff(owner, owner, new Buffs.SonaESelfMS(selfMs, auraDuration), 1, 1, auraDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.SonaEAura(AuraRadius, allyMs, allyDuration), 1, 1, auraDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);

            Buffs.SonaPassive.OnSongCast(owner, Buffs.SonaSong.E);
        }
    }

    // R — Crescendo (line stun + magic dmg; passive boosts Q/W/E auras)
    public class SonaR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Range: 1000, Radius: 140);

        private const float LineLength = 1000f;
        private const float HalfWidth = 140f;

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
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (50f + 100f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.5f);
            float stunDur = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 1.5f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            Vector3 end = start + dir * LineLength;
            end.Y = start.Y;
            FaceDirection(owner, end);

            SpellEffectCreate(out _, out _, "Sona_Base_R_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
            SpellEffectCreate(out _, out _, "Sona_Base_R_Missile.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, default, default, end,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, start + dir * (LineLength * 0.5f), LineLength * 0.6f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(unit)) continue;
                Vector3 toUnit = GetUnitPosition(unit) - start;
                toUnit.Y = 0;
                float proj = Vector3.Dot(toUnit, dir);
                if (proj < -50f || proj > LineLength + unit.CollisionRadius) continue;
                float perp = (toUnit - dir * proj).Length();
                if (perp > HalfWidth + unit.CollisionRadius) continue;

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                ApplyStun(owner, unit, stunDur);
                SpellEffectCreate(out _, out _, "Sona_Base_R_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);
            }
        }
    }

    // ExtraSpell / attack override stubs
    public class SonaWMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaQAttack : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaWAttack : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaEAttack : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaQAttackUpgrade : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaWAttackUpgrade : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SonaEAttackUpgrade : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
}

namespace Buffs
{
    public enum SonaSong { Q, W, E }

    public class SonaPassive : BuffScript
    {
        private sealed class State
        {
            public int Stacks;
            public SonaSong LastSong = SonaSong.Q;
            public bool Ready;
        }

        private static readonly Dictionary<uint, State> States = new();
        private static readonly float[] PowerChordBase =
            { 13, 20, 27, 35, 43, 52, 62, 72, 82, 92, 102, 112, 122, 132, 147, 162, 177, 192 };

        private static State For(uint netId)
        {
            if (!States.TryGetValue(netId, out var s))
            {
                s = new State();
                States[netId] = s;
            }
            return s;
        }

        private static readonly Dictionary<uint, SonaPassive> Instances = new();

        static SonaPassive()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                States.Remove(c.NetId);
                Instances.Remove(c.NetId);
            };
        }

        public static void Reset(uint netId) => States[netId] = new State();

        public static void OnSongCast(ObjAIBase sona, SonaSong song)
        {
            var s = For(sona.NetId);
            s.LastSong = song;
            if (!s.Ready)
            {
                s.Stacks++;
                if (s.Stacks >= 3)
                {
                    s.Stacks = 0;
                    s.Ready = true;
                    if (Instances.TryGetValue(sona.NetId, out var inst))
                    {
                        inst.AddBuff(sona, sona, new SonaPowerChordReady(song), 1, 1, 25000f,
                            BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                    }
                }
            }
            else if (Instances.TryGetValue(sona.NetId, out var inst))
            {
                inst.AddBuff(sona, sona, new SonaPowerChordReady(song), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaPassive",
            BuffTextureName = "Sona_Passive_Charged.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase sona)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            var s = For(sona.NetId);
            if (!s.Ready) return;
            s.Ready = false;
            SpellBuffRemove(sona, nameof(SonaPowerChordReady), sona);

            int lvlIdx = Math.Clamp(GetLevel(sona), 1, 18) - 1;
            float ap = GetFlatMagicDamageMod(sona);
            float pcDamage = PowerChordBase[lvlIdx] + ap * 0.2f;

            switch (s.LastSong)
            {
                case SonaSong.Q:
                    pcDamage *= 1.40f;
                    SpellEffectCreate(out _, out _, "Sona_Base_Q_PowerChord_Tar.troy", default, GetTeamID_CS(sona), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, sona, false, target, default, default, target, default, default,
                        true, false, false, false, false);
                    break;
                case SonaSong.W:
                    float dmgRed = 0.20f + (ap / 100f) * 0.02f;
                    AddBuff(sona, target, new SonaWDiminuendo(dmgRed), 1, 1, 3f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                    SpellEffectCreate(out _, out _, "Sona_Base_W_Powerchord_Tar.troy", default, GetTeamID_CS(sona), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, sona, false, target, default, default, target, default, default,
                        true, false, false, false, false);
                    break;
                case SonaSong.E:
                    float slow = 0.40f + (ap / 100f) * 0.04f;
                    AddBuff(sona, target, new SonaETempo(slow), 1, 1, 2f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    SpellEffectCreate(out _, out _, "Sona_Base_E_Powerchord_Tar.troy", default, GetTeamID_CS(sona), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, sona, false, target, default, default, target, default, default,
                        true, false, false, false, false);
                    break;
            }

            ApplyDamage(sona, target, pcDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, sona);
        }
    }

    public class SonaPowerChordReady : BuffScript
    {
        private readonly SonaSong song;
        private EffectEmitter? fx;

        public SonaPowerChordReady(SonaSong song = SonaSong.Q) => this.song = song;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaPowerChordReady",
            BuffTextureName = "Sona_Passive_Charged.dds",
        };

        public override void OnActivate()
        {
            string troy = song switch
            {
                SonaSong.W => "Sona_Base_W_PCReady_CoreRings.troy",
                SonaSong.E => "Sona_Base_E_PCReady_CoreRings.troy",
                _ => "Sona_Base_Q_PCReady_CoreRings.troy",
            };
            SpellEffectCreate(out fx, out _, troy, default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();
    }

    public class SonaWDiminuendo : BuffScript
    {
        private readonly float reduction;

        public SonaWDiminuendo(float reduction = 0.20f) => this.reduction = reduction;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaWDiminuendo",
            BuffTextureName = "Sona_W.dds",
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_TRUE)
            {
                damageAmount *= Math.Max(0.1f, 1f - reduction);
            }
        }
    }

    public class SonaETempo : BuffScript
    {
        private readonly float slow;

        public SonaETempo(float slow = 0.40f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaETempo",
            BuffTextureName = "Sona_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
    }

    public class SonaQAura : BuffScript
    {
        private readonly float radius;
        private readonly float bonusDmg;
        private readonly float buffDur;
        private readonly HashSet<uint> tagged = new();
        private EffectEmitter? zoneFx;

        public SonaQAura(float radius = 350f, float bonusDmg = 20f, float buffDur = 5f)
        {
            this.radius = radius;
            this.bonusDmg = bonusDmg;
            this.buffDur = buffDur;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaQAura",
            BuffTextureName = "Sona_Q.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out zoneFx, out _, "Sona_Base_Q_Zone.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => zoneFx?.SetToRemove();

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase sona || IsDead(sona)) return;
            foreach (var ally in GetUnitsInArea(sona, GetUnitPosition(sona), radius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally) || !tagged.Add(ally.NetId)) continue;
                AddBuff(sona, ally, new SonaQAllyBuff(bonusDmg), 1, 1, buffDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                ApplyAssistMarker(sona, ally, 10f);
            }
        }
    }

    public class SonaQAllyBuff : BuffScript
    {
        private readonly float bonusDmg;
        private bool consumed;

        public SonaQAllyBuff(float bonusDmg = 20f) => this.bonusDmg = bonusDmg;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaQProcAttacker",
            BuffTextureName = "Sona_Q.dds",
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (consumed || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null) return;
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding) return;
            consumed = true;
            ApplyDamage(attacker, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, attacker);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class SonaWAura : BuffScript
    {
        private readonly float radius;
        private readonly float shieldAmt;
        private readonly HashSet<uint> tagged = new();
        private EffectEmitter? zoneFx;

        public SonaWAura(float radius = 350f, float shieldAmt = 35f)
        {
            this.radius = radius;
            this.shieldAmt = shieldAmt;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaWAura",
            BuffTextureName = "Sona_W.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out zoneFx, out _, "Sona_Base_W_Zone.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => zoneFx?.SetToRemove();

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase sona || IsDead(sona)) return;
            foreach (var ally in GetUnitsInArea(sona, GetUnitPosition(sona), radius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally) || !tagged.Add(ally.NetId)) continue;
                AddBuff(sona, ally, new SonaWShield(shieldAmt), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                ApplyAssistMarker(sona, ally, 10f);
            }
        }
    }

    public class SonaWShield : BuffScript
    {
        private readonly float amount;
        private Shield? shield;
        private EffectEmitter? fx;

        public SonaWShield(float amount = 35f) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaWShield",
            BuffTextureName = "Sona_W.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield(attacker, owner, amount, true, true);
            SpellEffectCreate(out fx, out _, "Sona_Base_W_Shield.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            if (shield != null) RemoveShield(owner, shield);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f) SpellBuffRemoveCurrent(owner);
        }
    }

    public class SonaEAura : BuffScript
    {
        private readonly float radius;
        private readonly float allyMs;
        private readonly float allyDur;
        private readonly HashSet<uint> tagged = new();
        private EffectEmitter? zoneFx;

        public SonaEAura(float radius = 350f, float allyMs = 0.10f, float allyDur = 1.5f)
        {
            this.radius = radius;
            this.allyMs = allyMs;
            this.allyDur = allyDur;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaEAura",
            BuffTextureName = "Sona_E.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out zoneFx, out _, "Sona_Base_E_Zone.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => zoneFx?.SetToRemove();

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase sona || IsDead(sona)) return;
            foreach (var ally in GetUnitsInArea(sona, GetUnitPosition(sona), radius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally) || !tagged.Add(ally.NetId)) continue;
                AddBuff(sona, ally, new SonaEAllyMS(allyMs), 1, 1, allyDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
                ApplyAssistMarker(sona, ally, 10f);
            }
        }
    }

    public class SonaESelfMS : BuffScript
    {
        private readonly float initialMs;
        private readonly float duration;
        private float startTime;

        public SonaESelfMS(float initialMs = 0.13f, float duration = 3f)
        {
            this.initialMs = initialMs;
            this.duration = duration > 0 ? duration : 3f;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaESelfMS",
            BuffTextureName = "Sona_E.dds",
        };

        public override void OnActivate() => startTime = GetGameTime();

        public override void OnUpdateStats()
        {
            float remain = Math.Clamp(1f - (GetGameTime() - startTime) / duration, 0.2f, 1f);
            IncPercentMovementSpeedMod(owner, initialMs * remain);
        }
    }

    public class SonaEAllyMS : BuffScript
    {
        private readonly float ms;

        public SonaEAllyMS(float ms = 0.10f) => this.ms = ms;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SonaEAllyMS",
            BuffTextureName = "Sona_E.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, ms);
    }
}

namespace CharScripts
{
    public class CharScriptSona : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [0, 3];       // Q -> R; exclude W/E
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.30f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.42f;

        public override void OnActivate()
        {
            Buffs.SonaPassive.Reset(owner.NetId);
            SetSpell(owner, 0, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.SonaQMissile));
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SonaPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
