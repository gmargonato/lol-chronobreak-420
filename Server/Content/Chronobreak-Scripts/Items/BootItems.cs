using Chronobreak.GameServer.GameObjects.SpellNS;

// 4.20 boots (Swiftness, Mobility, Ionian) and the enchanted boots. Movement speed, attack speed, armor, magic
// resist, magic penetration, tenacity and slow resist come from the item data; only the rest is scripted.
namespace ItemPassives
{
    public enum BootBase
    {
        Berserker,
        Sorcerer,
        Tabi,
        Mercury,
        Mobility,
        Ionian,
        Swiftness
    }

    public enum BootEnchant
    {
        None,
        Homeguard,
        Captain,
        Furor,
        Distortion,
        Alacrity
    }

    public abstract class Boots(BootBase boots, BootEnchant enchant) : ItemScript
    {
        private const float MobilityOutOfCombat = 5;
        private const float MobilityCombatSpeed = 25;
        private const float MobilitySpeed = 105;
        private const float HomeguardDisabled = 6;
        private const float HomeguardDecay = 8;
        private const float CaptainRadius = 1200;
        private const float FurorDuration = 2;
        private const float DistortionCooldown = 0.8f;

        private float lastCombat = float.NegativeInfinity;
        private float lastRenewal;
        private readonly float[] summonerCooldowns = new float[2];
        private bool teleporting;
        private Vector2 teleportStart;

        public override IReadOnlyDictionary<string, float> UniquePassives
        {
            get
            {
                var passives = new Dictionary<string, float>();
                if (enchant != BootEnchant.None)
                {
                    passives[enchant.ToString()] = 1;
                }
                if (boots == BootBase.Mobility)
                {
                    passives["Mobility"] = 1;
                }
                if (boots == BootBase.Tabi)
                {
                    passives["NinjaTabi"] = 1;
                }
                return passives;
            }
        }

        private bool Has(BootEnchant passive) => enchant == passive && IsUniqueActive(passive.ToString());

        private Spell? SummonerSpell(int index) => owner.Spells[(int)SpellSlotType.SummonerSpellSlots + index];

        public override void OnActivate()
        {
            // Buying Distortion does not shorten a cooldown that is already running.
            for (int i = 0; i < 2; i++)
            {
                summonerCooldowns[i] = SummonerSpell(i)?.CurrentCooldown ?? 0;
            }
            if (boots == BootBase.Tabi)
            {
                // A listener because the block needs the attacker: like Ninja Tabi it ignores turrets.
                ApiEventManager.OnPreTakeDamage.AddListener(this, owner, data =>
                {
                    if (data.DamageSource == DamageSource.DAMAGE_SOURCE_ATTACK && data.Attacker is not BaseTurret
                        && IsUniqueActive("NinjaTabi"))
                    {
                        data.Damage *= 0.9f;
                    }
                });
            }
        }

        public override void OnUpdateStats()
        {
            if (boots == BootBase.Ionian)
            {
                IncPercentCooldownMod(owner, -0.15f);
            }
            if (boots == BootBase.Mobility && IsUniqueActive("Mobility") && GetGameTime() - lastCombat < MobilityOutOfCombat)
            {
                IncFlatMovementSpeedMod(owner, BestOtherBoots() - MobilitySpeed);
            }
            if (Has(BootEnchant.Alacrity))
            {
                IncFlatMovementSpeedMod(owner, 20);
            }
            if (Has(BootEnchant.Distortion) && HasBuff(owner, "SummonerHaste"))
            {
                IncPercentMovementSpeedMod(owner, 0.13f);
            }
        }

        // What the engine's "best boots only" rule should leave while Mobility is slowed by combat.
        private float BestOtherBoots() => owner.ItemInventory.GetBaseItems()
            .Where(item => item != null && item.ItemData.IsBoots && item.ItemData.Id != ItemId
                && item.ItemData.MoveSpeed.FlatBonus < MobilitySpeed)
            .Select(item => item!.ItemData.MoveSpeed.FlatBonus)
            .Append(MobilityCombatSpeed)
            .Max();

        public override void OnUpdateActions()
        {
            bool renewBuffs = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.ExecutePeriodically(0.25f, ref lastRenewal, true);
            if (renewBuffs && Has(BootEnchant.Homeguard))
            {
                UpdateHomeguard();
            }
            if (renewBuffs && Has(BootEnchant.Captain))
            {
                UpdateCaptain();
            }
            if (Has(BootEnchant.Distortion))
            {
                UpdateDistortion();
            }
        }

        private void UpdateHomeguard()
        {
            if (owner is Champion { ShopEnabled: true } && !owner.Stats.IsDead
                && GetGameTime() - lastCombat >= HomeguardDisabled)
            {
                AddBuff(owner, owner, new Buffs.BootsHomeguardSpeed(), 1, 1, HomeguardDecay,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE);
            }
        }

        private void UpdateCaptain()
        {
            foreach (var ally in GetAllChampions())
            {
                if (ally == owner || ally.Team != owner.Team || ally.Stats.IsDead || ally.IsPathEnded()
                    || Vector2.Distance(ally.Position, owner.Position) > CaptainRadius
                    || Vector2.Dot(ally.CurrentWaypoint - ally.Position, owner.Position - ally.Position) <= 0)
                {
                    continue;
                }
                AddBuff(owner, ally, new Buffs.BootsCaptainSpeed(), 1, 1, 0.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE);
            }
        }

        private void UpdateDistortion()
        {
            for (int i = 0; i < 2; i++)
            {
                Spell? summoner = SummonerSpell(i);
                if (summoner == null)
                {
                    continue;
                }
                // A cooldown that went up has just started: shorten it once.
                if (summoner.SpellName is "SummonerFlash" or "SummonerHaste" or "SummonerTeleport"
                    && summoner.CurrentCooldown > summonerCooldowns[i] + 1)
                {
                    summoner.SetCooldown(summoner.CurrentCooldown * DistortionCooldown);
                }
                summonerCooldowns[i] = summoner.CurrentCooldown;
            }

            bool channeling = HasBuff(owner, "SummonerTeleport");
            if (channeling)
            {
                teleportStart = owner.Position;
            }
            // The champion only moves when the channel was completed.
            else if (teleporting && Vector2.Distance(teleportStart, owner.Position) > 50)
            {
                AddBuff(owner, owner, new Buffs.SummonerTeleportHaste(), 1, 1, 3,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
            teleporting = channeling;
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName == "SummonerFlash" && Has(BootEnchant.Distortion))
            {
                AddBuff(owner, owner, new Buffs.SummonerFlashHaste(), 1, 1, 1,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            EnterCombat();
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            EnterCombat();
            if (damageSource is DamageSource.DAMAGE_SOURCE_ATTACK or DamageSource.DAMAGE_SOURCE_SPELL
                && target is ObjAIBase and not BaseTurret && Has(BootEnchant.Furor))
            {
                AddBuff(owner, owner, new Buffs.BootsDeathmarchSpeed(), 1, 1, FurorDuration,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE);
            }
        }

        private void EnterCombat()
        {
            lastCombat = GetGameTime();
            if (enchant == BootEnchant.Homeguard)
            {
                SpellBuffRemove(owner, nameof(Buffs.BootsHomeguardSpeed), owner);
            }
        }
    }

    public class ItemID_3009() : Boots(BootBase.Swiftness, BootEnchant.None);
    public class ItemID_3117() : Boots(BootBase.Mobility, BootEnchant.None);
    public class ItemID_3158() : Boots(BootBase.Ionian, BootEnchant.None);

    public class ItemID_3250() : Boots(BootBase.Berserker, BootEnchant.Homeguard);
    public class ItemID_3251() : Boots(BootBase.Berserker, BootEnchant.Captain);
    public class ItemID_3252() : Boots(BootBase.Berserker, BootEnchant.Furor);
    public class ItemID_3253() : Boots(BootBase.Berserker, BootEnchant.Distortion);
    public class ItemID_3254() : Boots(BootBase.Berserker, BootEnchant.Alacrity);

    public class ItemID_3255() : Boots(BootBase.Sorcerer, BootEnchant.Homeguard);
    public class ItemID_3256() : Boots(BootBase.Sorcerer, BootEnchant.Captain);
    public class ItemID_3257() : Boots(BootBase.Sorcerer, BootEnchant.Furor);
    public class ItemID_3258() : Boots(BootBase.Sorcerer, BootEnchant.Distortion);
    public class ItemID_3259() : Boots(BootBase.Sorcerer, BootEnchant.Alacrity);

    public class ItemID_3260() : Boots(BootBase.Tabi, BootEnchant.Homeguard);
    public class ItemID_3261() : Boots(BootBase.Tabi, BootEnchant.Captain);
    public class ItemID_3262() : Boots(BootBase.Tabi, BootEnchant.Furor);
    public class ItemID_3263() : Boots(BootBase.Tabi, BootEnchant.Distortion);
    public class ItemID_3264() : Boots(BootBase.Tabi, BootEnchant.Alacrity);

    public class ItemID_3265() : Boots(BootBase.Mercury, BootEnchant.Homeguard);
    public class ItemID_3266() : Boots(BootBase.Mercury, BootEnchant.Captain);
    public class ItemID_3267() : Boots(BootBase.Mercury, BootEnchant.Furor);
    public class ItemID_3268() : Boots(BootBase.Mercury, BootEnchant.Distortion);
    public class ItemID_3269() : Boots(BootBase.Mercury, BootEnchant.Alacrity);

    public class ItemID_3270() : Boots(BootBase.Mobility, BootEnchant.Homeguard);
    public class ItemID_3271() : Boots(BootBase.Mobility, BootEnchant.Captain);
    public class ItemID_3272() : Boots(BootBase.Mobility, BootEnchant.Furor);
    public class ItemID_3273() : Boots(BootBase.Mobility, BootEnchant.Distortion);
    public class ItemID_3274() : Boots(BootBase.Mobility, BootEnchant.Alacrity);

    public class ItemID_3275() : Boots(BootBase.Ionian, BootEnchant.Homeguard);
    public class ItemID_3276() : Boots(BootBase.Ionian, BootEnchant.Captain);
    public class ItemID_3277() : Boots(BootBase.Ionian, BootEnchant.Furor);
    public class ItemID_3278() : Boots(BootBase.Ionian, BootEnchant.Distortion);
    public class ItemID_3279() : Boots(BootBase.Ionian, BootEnchant.Alacrity);

    public class ItemID_3280() : Boots(BootBase.Swiftness, BootEnchant.Homeguard);
    public class ItemID_3281() : Boots(BootBase.Swiftness, BootEnchant.Captain);
    public class ItemID_3282() : Boots(BootBase.Swiftness, BootEnchant.Furor);
    public class ItemID_3283() : Boots(BootBase.Swiftness, BootEnchant.Distortion);
    public class ItemID_3284() : Boots(BootBase.Swiftness, BootEnchant.Alacrity);
}

namespace Buffs
{
    /// <summary>Renewed while at the shop, so the speed only starts to decay after leaving it.</summary>
    public class BootsHomeguardSpeed : BuffScript
    {
        // The tooltip only says "vastly increases": share of the maximum restored per second at the shop.
        private const float Regen = 0.1f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BootsHomeguardSpeed",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 2f * Buff.RemainingDuration / Buff.Duration);
            if (owner is Champion { ShopEnabled: true })
            {
                IncFlatHPRegenMod(owner, Regen * owner.Stats.HealthPoints.Total);
                IncFlatPARRegenMod(owner, Regen * GetMaxPAR(owner));
            }
        }
    }

    public class BootsCaptainSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BootsCaptainSpeed",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.1f);
        }
    }

    public class BootsDeathmarchSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BootsDeathmarchSpeed",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.12f * Buff.RemainingDuration / Buff.Duration);
        }
    }

    public class SummonerFlashHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerFlashHaste",
            BuffTextureName = "Summoner_flash.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.2f);
        }
    }

    public class SummonerTeleportHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerTeleportHaste",
            BuffTextureName = "Summoner_teleport.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.3f);
        }
    }
}
