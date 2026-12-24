using System;
using GameServerCore;
using VelKoz;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace CharScripts
{
    public class CharScriptVelkoz : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.VelkozPassive(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            GrantOpeningWCharges();
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 1)
            {
                GrantOpeningWCharges();
            }
        }

        public override void OnResurrect()
        {
            int rank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank > 0 && VelkozPackage.WCharges(owner) < VelkozPackage.WMaxAmmo
                && GetBuffCountFromAll(owner, nameof(Buffs.VelkozWRecharge)) == 0)
            {
                AddBuff(owner, owner, new Buffs.VelkozWRecharge(), 1, 1, VelkozPackage.WRechargeSeconds(owner),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target is null || target is BaseTurret)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            // Organic Deconstruction: basic attacks refresh the 7s duration without adding a stack.
            int stacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.VelkozResearchStack));
            if (stacks > 0)
            {
                AddBuff(owner, target, new Buffs.VelkozResearchStack(), 3, 0, VelkozPackage.ResearchDuration,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }

        private void GrantOpeningWCharges()
        {
            int rank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0 || VelkozPackage.WCharges(owner) > 0)
            {
                return;
            }
            AddBuff(owner, owner, new Buffs.VelkozW(), VelkozPackage.WMaxAmmo, VelkozPackage.WMaxAmmo, 25000,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class VelkozPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VelkozPassive",
            BuffTextureName = "Velkoz_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class VelkozResearchStack : BuffScript
    {
        private EffectEmitter? stackFx1;
        private EffectEmitter? stackFx2;
        private int shownStacks;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VelkozResearchStack",
            BuffTextureName = "Velkoz_Passive.dds",
        };

        public override void OnActivate()
        {
            RefreshVisuals();
        }

        public override void OnUpdateActions()
        {
            int stacks = GetBuffCountFromCaster(owner, attacker, nameof(VelkozResearchStack));
            if (stacks != shownStacks)
            {
                RefreshVisuals();
            }
        }

        public override void OnDeactivate(bool expired)
        {
            ClearVisuals();
        }

        private void RefreshVisuals()
        {
            ClearVisuals();
            int stacks = GetBuffCountFromCaster(owner, attacker, nameof(VelkozResearchStack));
            shownStacks = stacks;
            if (stacks >= 2)
            {
                SpellEffectCreate(out stackFx2, out _, "Velkoz_Base_P_Research2.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    false, false, false, false, false);
            }
            else if (stacks == 1)
            {
                SpellEffectCreate(out stackFx1, out _, "velkoz_base_p_research1.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    false, false, false, false, false);
            }
        }

        private void ClearVisuals()
        {
            if (stackFx1 is not null)
            {
                SpellEffectRemove(stackFx1);
                stackFx1 = null;
            }
            if (stackFx2 is not null)
            {
                SpellEffectRemove(stackFx2);
                stackFx2 = null;
            }
        }
    }

    public class VelkozQSlow : BuffScript
    {
        private readonly float initialSlow;
        private readonly float duration;
        private float startTime;

        public VelkozQSlow(float initialSlow = 0.70f, float duration = 1.0f)
        {
            this.initialSlow = initialSlow;
            this.duration = Math.Max(0.1f, duration);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "VelkozQSlow",
            BuffTextureName = "Velkoz_Q.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            startTime = GetGameTime();
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            float elapsed = Math.Max(0f, GetGameTime() - startTime);
            float factor = Math.Clamp(1f - elapsed / duration, 0f, 1f);
            IncPercentMultiplicativeMovementSpeedMod(owner, -initialSlow * factor);
        }
    }

    public class VelkozRSlow : BuffScript
    {
        private readonly float slowAmount;

        public VelkozRSlow(float slowAmount = 0.20f)
        {
            this.slowAmount = slowAmount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "VelkozRSlow",
            BuffTextureName = "Velkoz_R.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowAmount);
        }
    }

    public class VelkozEStun : BuffScript
    {
        private readonly Vector3 knockbackTarget;
        private readonly bool pushAway;
        private EffectEmitter? stunFx;

        public VelkozEStun(Vector3 knockbackTarget = default, bool pushAway = false)
        {
            this.knockbackTarget = knockbackTarget;
            this.pushAway = pushAway;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VelkozEStun",
            BuffTextureName = "Velkoz_E.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            if (pushAway)
            {
                Move(owner, knockbackTarget, 350f, 25f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, 175f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            }
            else
            {
                Vector3 bounce = GetRandomPointInAreaUnit(owner, 10, 10);
                Move(owner, bounce, 10f, 25f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            }

            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            ApplyAssistMarker(attacker, owner, 10);
            SpellEffectCreate(out stunFx, out _, "Velkoz_Base_E_Stun_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
            if (stunFx is not null)
            {
                SpellEffectRemove(stunFx);
                stunFx = null;
            }
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }
}
