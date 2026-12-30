// Sivir R - On The Hunt (4.20).
// Fixes vs. the CBProject-Converted baseline (Spells/OnTheHunt.cs, OnTheHuntAuraBuff.cs):
//  - Numbers were hardcoded placeholders {0.25f}/{0.3,0.45,0.6}/{15} that don't match
//    SivirR.ini at all. The real tooltip (game_spell_tooltip_SivirR) is:
//      Passive: Sivir gains Effect1Amount% Attack Speed while Ricochet is active.
//      Active: rallies allies for Effect3Amount seconds, granting an initial Effect4Amount%
//      Move Speed bonus that decays to Effect2Amount% after Effect5Amount seconds.
//    i.e. the move speed bonus decays over time (it never did before), and the Attack Speed
//    bonus is a passive tied to Sivir's W buff being active, not a flat buff slapped on cast.
//  - Buffs.OnTheHunt requested "OntheHuntBase_buf.troy" and OnTheHuntAuraBuff requested
//    "OntheHunt_buf.troy", neither of which exists in ContentCache.json. Real 4.20 particles:
//    "Sivir_base_R_buf.troy" (self) / "Sivir_Base_R_alliesbuf.troy" (allies).
// ExecutePeriodically/GetUnitsInArea live in the "Converted" Functions_CS helper, which
// Chronobreak-Scripts' Globals.cs doesn't statically import (unlike CBProject-Converted's).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class SivirR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // SivirR.ini (1-indexed):
            //   Effect1 = 40/60/80% passive AS while Ricochet is active
            //   Effect2 = 20% reduced MS after initial burst
            //   Effect3 = 8s total duration
            //   Effect4 = 60% initial MS burst
            //   Effect5 = 2/4/6s initial MS burst duration
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float initialMoveSpeed = data.Effect4Amount[rank] / 100f;
            float finalMoveSpeed = data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank];
            float initialBurstDuration = data.Effect5Amount[rank];

            AddBuff(attacker, attacker, new Buffs.SivirR(initialMoveSpeed, finalMoveSpeed, initialBurstDuration), 1, 1,
                duration, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    // Both named as the client's own buffs, which gives them the icon with the timer.
    // Self buff: decaying Move Speed, refreshed onto nearby allies each second.
    public class SivirR : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // As in SivirR.lua. Sivir_Base_R_Boost is a trail that fades after 4 of the 8 seconds.
            AutoBuffActivateAttachBoneName = new[] { "C_Buffbone_Glb_Layout_Loc" },
            AutoBuffActivateEffect = new[] { "Sivir_base_R_buf.troy" },
            BuffName = "On The Hunt",
            BuffTextureName = "Sivir_R.dds",
        };

        private readonly float initialMoveSpeed;
        private readonly float finalMoveSpeed;
        private readonly float decayTime;
        private float lastTimeExecuted;
        private float burstEndTime;

        public SivirR(float initialMoveSpeed = 0, float finalMoveSpeed = 0, float decayTime = 1)
        {
            this.initialMoveSpeed = initialMoveSpeed;
            this.finalMoveSpeed = finalMoveSpeed;
            this.decayTime = decayTime <= 0 ? 1 : decayTime;
        }

        private float CurrentMoveSpeed()
        {
            return lifeTime < decayTime ? initialMoveSpeed : finalMoveSpeed;
        }

        public override void OnActivate()
        {
            burstEndTime = GetGameTime() + decayTime;
            RefreshAllies();
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, CurrentMoveSpeed());
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref lastTimeExecuted, false))
            {
                RefreshAllies();
            }
        }

        private void RefreshAllies()
        {
            float duration = GetBuffRemainingDuration(owner, nameof(SivirR));
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 1000,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                AddBuff(attacker, unit, new SivirRAuraBuff(initialMoveSpeed, finalMoveSpeed, burstEndTime), 1, 1,
                    duration, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // Ally-side copy of the same decaying Move Speed bonus (no Attack Speed component in 4.20;
    // the Attack Speed half of the tooltip is Sivir's own passive, see SivirOnTheHuntPassive).
    public class SivirRAuraBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "root" },
            AutoBuffActivateEffect = new[] { "Sivir_Base_R_alliesbuf.troy" },
            BuffName = "On The Hunt",
            BuffTextureName = "Sivir_R.dds",
        };

        private readonly float initialMoveSpeed;
        private readonly float finalMoveSpeed;
        private readonly float burstEndTime;

        public SivirRAuraBuff(float initialMoveSpeed = 0, float finalMoveSpeed = 0, float burstEndTime = 0)
        {
            this.initialMoveSpeed = initialMoveSpeed;
            this.finalMoveSpeed = finalMoveSpeed;
            this.burstEndTime = burstEndTime;
        }

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            float moveSpeed = GetGameTime() < burstEndTime ? initialMoveSpeed : finalMoveSpeed;
            IncPercentMovementSpeedMod(owner, moveSpeed);
        }
    }

    // Always-on passive granted once R is learned (SivirR.ini Effect1Level = 40/60/80%):
    // "Sivir gains Effect1Amount% Attack Speed while Ricochet is active." Applied for Sivir's
    // whole life by CharScriptSivir.OnActivate, like her other passives.
    public class SivirOnTheHuntPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SivirOnTheHuntPassive",
            BuffTextureName = "Sivir_Deadeye.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            var ai = (ObjAIBase)owner;
            int rank = System.Math.Clamp(ai.Spells.R.Level, 1, 3);
            if (ai.Spells.R.Level <= 0 || !HasBuff(owner, nameof(Ricochet)))
            {
                return;
            }

            float bonus = ai.Spells.R.Data.Effect1Amount[rank] / 100f;
            IncPercentAttackSpeedMod(owner, bonus);
        }
    }
}
