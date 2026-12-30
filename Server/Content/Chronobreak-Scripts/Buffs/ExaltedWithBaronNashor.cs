using System;
using Chronobreak.GameServer.GameObjects.StatsNS;
using GameServerLib.Services;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Buffs;

public class ExaltedWithBaronNashor : BuffScript
{
    private const float BonusAttackDamage = 40f;
    private const float BonusAbilityPower = 40f;
    private const float MinionAuraRadius = 1000f;
    private const float MinionAuraTickSeconds = 0.5f;
    private const float MinionBuffDurationSeconds = 1.5f;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.COMBAT_ENCHANCER,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "HandOfBaron",
        BuffTextureName = "Averdrian_AstralBeam.dds",
        NonDispellable = true,
        PersistsThroughDeath = false
    };

    private StatsModifier? _stats;
    private EffectEmitter? _auraFx;
    private string _previousRecallSpell = "Recall";
    private bool _swappedRecall;
    private bool _pendingRecallSwap;
    private float _lastAuraTick;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        _stats = new StatsModifier();
        _stats.AttackDamage.FlatBonus = BonusAttackDamage;
        _stats.AbilityPower.FlatBonus = BonusAbilityPower;
        owner.AddStatModifier(_stats);

        _auraFx = new EffectEmitter("nashor_rune_buf.troy", owner, owner, owner);
        SpecialEffectService.SpawnFx([_auraFx], owner.NetId);

        if (owner is Champion champion)
        {
            var currentRecall = champion.Spells[(int)SpellSlotType.BluePillSlot]?.SpellName;
            if (!string.IsNullOrEmpty(currentRecall)
                && !currentRecall.Equals("SuperRecall", StringComparison.OrdinalIgnoreCase))
            {
                _previousRecallSpell = currentRecall;
            }

            TrySwapRecall(champion, "SuperRecall");
        }

        EmpowerNearbyMinions();
    }

    public override void OnUpdateActions()
    {
        if (owner == null || owner.Stats.IsDead)
        {
            return;
        }

        if (_pendingRecallSwap && owner is Champion champion)
        {
            TrySwapRecall(champion, "SuperRecall");
        }

        if (ExecutePeriodically(MinionAuraTickSeconds, ref _lastAuraTick, false))
        {
            EmpowerNearbyMinions();
        }
    }

    public override void OnDeactivate(bool expired)
    {
        if (owner != null && _stats != null)
        {
            owner.RemoveStatModifier(_stats);
            _stats = null;
        }

        _auraFx?.SetToRemove();
        _auraFx = null;

        if (owner is Champion champion && _swappedRecall)
        {
            RestoreRecallWhenIdle(champion, _previousRecallSpell);
            _swappedRecall = false;
        }
        _pendingRecallSwap = false;
    }

    private void TrySwapRecall(Champion champion, string targetSpell)
    {
        var current = champion.Spells[(int)SpellSlotType.BluePillSlot];
        if (current != null && current.State is SpellState.CASTING or SpellState.CHANNELING)
        {
            _pendingRecallSwap = true;
            return;
        }

        _pendingRecallSwap = false;
        champion.SetSpell(targetSpell, (int)SpellSlotType.BluePillSlot, true);
        _swappedRecall = true;
    }

    private static void RestoreRecallWhenIdle(Champion champion, string previousSpell)
    {
        var current = champion.Spells[(int)SpellSlotType.BluePillSlot];
        if (current == null || current.State is not (SpellState.CASTING or SpellState.CHANNELING))
        {
            champion.SetSpell(previousSpell, (int)SpellSlotType.BluePillSlot, true);
            return;
        }

        // Preserve an in-flight Empowered Recall channel; restore normal Recall once the channel finishes.
        GameScriptTimer? timer = null;
        timer = OldAPI.CreateTimer(0.2f, () =>
        {
            if (OldAPI.HasBuff(champion, nameof(ExaltedWithBaronNashor)))
            {
                timer?.EndTimerWithoutCallback();
                return;
            }

            var spell = champion.Spells[(int)SpellSlotType.BluePillSlot];
            if (spell == null || spell.State is not (SpellState.CASTING or SpellState.CHANNELING))
            {
                champion.SetSpell(previousSpell, (int)SpellSlotType.BluePillSlot, true);
                timer?.EndTimerWithoutCallback();
            }
        }, executeImmediately: false, repeat: true);
    }

    private void EmpowerNearbyMinions()
    {
        if (owner is not ObjAIBase casterUnit || owner.Stats.IsDead)
        {
            return;
        }

        foreach (var unit in OldAPI.GetUnitsInRange(owner, MinionAuraRadius, true))
        {
            if (unit is LaneMinion minion && minion.Team == owner.Team && !minion.Stats.IsDead)
            {
                OldAPI.AddBuff(nameof(ExaltedWithBaronNashorMinion), MinionBuffDurationSeconds, 1, null, minion, casterUnit);
            }
        }
    }
}
