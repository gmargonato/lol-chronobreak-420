using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using Chronobreak.GameServer.API;

namespace Spells
{
    // Consume (4.20): single-target true damage + self heal on a minion or monster, plus
    // "Well Fed" monster-family bonuses (Consume.ini Effect3-6).
    public class Consume : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is Champion || target is not Minion || ApiFunctionManager.IsWard(target) || ApiFunctionManager.IsStructure(target))
            {
                return false;
            }
            if (target is Chronobreak.GameServer.GameObjects.NeutralMinion)
            {
                return true;
            }
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.80f)
            {
                return true;
            }
            int rank = System.Math.Clamp(level, 1, 5);
            if (target.Stats.CurrentHealth <= spell.Data.Effect1Amount[rank]
                && (owner.Stats.ManaPoints.Total <= 0 || owner.Stats.CurrentMana >= owner.Stats.ManaPoints.Total * 0.45f))
            {
                return true;
            }
            return false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;

            SpellEffectCreate(out _, out _, "yeti_Consume_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            // Effect1 = true damage dealt to the target (400/550/700/850/1000).
            float trueDamage = data.Effect1Amount[rank];
            ApplyDamage(owner, target, trueDamage, DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 1, false, false, owner);

            // Effect2 = flat heal (70/115/160/205/250), Coefficient = AP ratio (0.75).
            float heal = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            IncHealth(owner, heal, owner);

            // Effect3 = duration (120/150/180/210/240s) of the Well Fed monster-family buff.
            // Effect4 = 0.01 (1% max HP bonus magic damage on attacks & spells - Other Monsters)
            // Effect5 = 0.10 (10% max HP & increased size - Elemental)
            // Effect6 = 0.15 (15% MS for 3s on kill - Animals / Undead)
            float buffDuration = data.Effect3Amount[rank];
            if (buffDuration > 0 && target is Chronobreak.GameServer.GameObjects.NeutralMinion)
            {
                string model = target.Model?.ToLowerInvariant() ?? "";
                if (model.Contains("golem") || model.Contains("krug") || model.Contains("blue"))
                {
                    AddBuff(owner, owner, new Buffs.NunuQBuffElemental(data.Effect5Amount[rank]), 1, 1, buffDuration,
                        BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
                else if (model.Contains("wolf") || model.Contains("murkwolf") || model.Contains("wraith") ||
                         model.Contains("wight") || model.Contains("gromp") || model.Contains("razorbeak") ||
                         model.Contains("raptor") || model.Contains("crab"))
                {
                    AddBuff(owner, owner, new Buffs.NunuQBuffAnimal(data.Effect6Amount[rank]), 1, 1, buffDuration,
                        BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
                else
                {
                    AddBuff(owner, owner, new Buffs.NunuQBuffOther(data.Effect4Amount[rank]), 1, 1, buffDuration,
                        BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
            }
        }
    }
}

namespace Buffs
{
    // Elemental (Golem/Krug/Blue): +10% max Health and increased size.
    public class NunuQBuffElemental : BuffScript
    {
        private readonly float maxHealthPercent;

        public NunuQBuffElemental(float maxHealthPercent = 0.1f)
        {
            this.maxHealthPercent = maxHealthPercent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NunuQBuffGolem",
            BuffTextureName = "Yeti_Consume.dds",
        };

        private float maxHealthBefore;

        public override void OnActivate()
        {
            maxHealthBefore = GetMaxHealth(owner);
        }

        public override void OnUpdateActions()
        {
            // Gaining bonus max Health also grants that amount of current Health, once the stats include it.
            float gained = GetMaxHealth(owner) - maxHealthBefore;
            if (maxHealthBefore > 0 && gained > 0)
            {
                IncHealth(owner, gained, owner);
                maxHealthBefore = 0;
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentHPPoolMod(owner, maxHealthPercent);
            IncScaleSkinCoef(0.15f, owner);
        }
    }

    // Animal / Undead (Wolf/Wraith/Wight/Gromp/Razorbeak): killing a unit grants +15% MS for 3s.
    public class NunuQBuffAnimal : BuffScript
    {
        private readonly float moveSpeedPercentOnKill;

        public NunuQBuffAnimal(float moveSpeedPercentOnKill = 0.15f)
        {
            this.moveSpeedPercentOnKill = moveSpeedPercentOnKill;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NunuQBuffWolf",
            BuffTextureName = "Yeti_Consume.dds",
        };

        public override void OnKill(AttackableUnit target)
        {
            AddBuff((ObjAIBase)owner, owner, new NunuQBuffAnimalHaste(moveSpeedPercentOnKill), 1, 1, 3f,
                BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    public class NunuQBuffAnimalHaste : BuffScript
    {
        private readonly float moveSpeedPercent;

        public NunuQBuffAnimalHaste(float moveSpeedPercent = 0.15f)
        {
            this.moveSpeedPercent = moveSpeedPercent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Spooky Snacks",
            BuffTextureName = "Yeti_Consume.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedPercent);
        }
    }

    // Other Monsters (Lizard/Red/Dragon/Baron): attacks and spells deal +1% of Nunu's max HP as magic damage.
    public class NunuQBuffOther : BuffScript
    {
        public float BonusMagicDamagePercentMaxHealth { get; }
        private bool dealingBonusDamage;

        public NunuQBuffOther(float bonusMagicDamagePercentMaxHealth = 0.01f)
        {
            BonusMagicDamagePercentMaxHealth = bonusMagicDamagePercentMaxHealth;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NunuQBuffLizard",
            BuffTextureName = "Yeti_Consume.dds",
        };

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (dealingBonusDamage || target == null || target == owner || target.Team == owner.Team ||
                ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK &&
                damageSource != DamageSource.DAMAGE_SOURCE_SPELL &&
                damageSource != DamageSource.DAMAGE_SOURCE_SPELLAOE)
            {
                return;
            }

            dealingBonusDamage = true;
            try
            {
                float bonusDamage = GetMaxHealth(owner) * BonusMagicDamagePercentMaxHealth;
                if (bonusDamage > 0)
                {
                    ApplyDamage((ObjAIBase)owner, target, bonusDamage, DamageType.DAMAGE_TYPE_MAGICAL,
                        DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, (ObjAIBase)owner);
                }
            }
            finally
            {
                dealingBonusDamage = false;
            }
        }
    }
}
