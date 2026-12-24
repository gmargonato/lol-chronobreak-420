namespace Spells
{
    public class SummonerTeleport : SpellScript
    {
        private const float BaseCooldown = 300;
        private const float ChannelDuration = 3.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(ChannelDuration, 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(avatarVars.SummonerCooldown(Buffs.SummonerTeleport.CancelCooldown), 3, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(avatarVars.SummonerCooldown(Buffs.SummonerTeleport.TurretCooldown), 4, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            charVars.TeleportCancelled = false;
            Vector3 castPosition = GetRandomPointInAreaUnit(target, 100, 50);
            AddBuff(owner, owner, new Buffs.SummonerTeleport(castPosition, ChannelDuration, target), 1, 1, ChannelDuration, BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            if (target is BaseTurret)
            {
                AddBuff(attacker, target, new Buffs.Teleport_Turret(), 1, 1, ChannelDuration, BuffAddType.RENEW_EXISTING, BuffType.STUN, 0, true, false, false);
            }
            else if (target is ObjAIBase)
            {
                AddBuff(attacker, target, new Buffs.Teleport_Target(), 1, 1, 0.1f + ChannelDuration, BuffAddType.RENEW_EXISTING, BuffType.STUN, 0, true, false, false);
            }
            if (GetBuffCountFromCaster(target, default, nameof(Buffs.SharedWardBuff)) > 0)
            {
                AddBuff(attacker, target, new Buffs.Destealth(), 1, 1, 1 + ChannelDuration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class SummonerTeleport : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Teleport",
            BuffTextureName = "Summoner_teleport.dds",
        };

        public const float TurretCooldown = 240;
        public const float CancelCooldown = 200;
        private const float BaseCooldown = 300;

        readonly Vector3 castPosition;
        readonly float buffDuration;
        readonly AttackableUnit destination;
        bool interrupted;
        EffectEmitter allyEffect;
        EffectEmitter enemyEffect;
        float activateTime;
        int slotNum = -1;

        public SummonerTeleport(Vector3 castPosition = default, float buffDuration = default, AttackableUnit destination = default)
        {
            this.castPosition = castPosition;
            this.buffDuration = buffDuration;
            this.destination = destination;
        }

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (type
                is BuffType.SILENCE
                or BuffType.FEAR
                or BuffType.CHARM
                or BuffType.SLEEP
                or BuffType.STUN
                or BuffType.TAUNT
                or BuffType.SUPPRESSION)
            {
                interrupted = true;
                SpellBuffRemove(owner, nameof(Buffs.SummonerTeleport), (ObjAIBase)owner);
            }
            return true;
        }

        public override void OnActivate()
        {
            activateTime = GetGameTime();
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            SpellEffectCreate(out allyEffect, out enemyEffect, "global_ss_teleport_blue.troy", "global_ss_teleport_red.troy", GetTeamID_CS(owner), 10, bindObject: owner, targetObject: owner);
            for (int slot = 0; slot < 2; slot++)
            {
                if (GetSlotSpellName((ObjAIBase)owner, slot, SpellbookType.SPELLBOOK_SUMMONER, SpellSlotType.SpellSlots) == nameof(Spells.SummonerTeleport))
                {
                    slotNum = slot;
                    SetSlot(nameof(Spells.TeleportCancel), 1);
                    break;
                }
            }
            SetChannelState(true);
        }

        public override void OnUpdateStats()
        {
            SetChannelState(true);
        }

        public override void OnDeactivate(bool expired)
        {
            bool completed = !charVars.TeleportCancelled && !interrupted && !IsDead(owner)
                && GetGameTime() - activateTime + 0.1f >= buffDuration;

            SpellEffectRemove(allyEffect);
            SpellEffectRemove(enemyEffect);
            // Frees the minion or ward, also when the channel was cut short.
            if (destination is ObjAIBase)
            {
                SpellBuffRemove(destination, nameof(Buffs.Teleport_Target), (ObjAIBase)owner);
                SpellBuffRemove(destination, nameof(Buffs.Teleport_Turret), (ObjAIBase)owner);
            }

            float cooldown = CancelCooldown;
            if (completed)
            {
                cooldown = destination is BaseTurret ? TurretCooldown : BaseCooldown;
                SpellEffectCreate(out _, out _, "global_ss_teleport_flash_blue.troy", "global_ss_teleport_flash_red.troy", GetTeamID_CS(owner), 10, pos: owner.Position3D, targetObject: owner);
                DestroyMissileForTarget(owner);
                TeleportToPosition(owner, castPosition);
                SpellEffectCreate(out _, out _, "global_ss_teleport_arrive_blue.troy", "global_ss_teleport_arrive_red.troy", GetTeamID_CS(owner), 10, bindObject: owner, targetObject: owner);
            }

            SetChannelState(false);
            if (slotNum >= 0)
            {
                SetSlot(nameof(Spells.SummonerTeleport), avatarVars.SummonerCooldown(cooldown));
            }
        }

        // Silenced rather than unable to cast, so that Teleport can be reactivated to cancel it.
        private void SetChannelState(bool channeling)
        {
            SetCanAttack(owner, !channeling);
            SetCanMove(owner, !channeling);
            SetSilenced(owner, channeling);
        }

        private void SetSlot(string spellName, float cooldown)
        {
            SetSpell((ObjAIBase)owner, slotNum, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, spellName);
            SetSlotSpellCooldownTime((ObjAIBase)owner, slotNum, SpellbookType.SPELLBOOK_SUMMONER, SpellSlotType.SpellSlots, cooldown);
        }
    }
}
