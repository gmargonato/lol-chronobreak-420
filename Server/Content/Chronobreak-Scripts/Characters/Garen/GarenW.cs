using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace Spells
{
    // Courage (Garen.ini Spell2=GarenW; Spells/GarenW.ini).
    // PASSIVE (game_buff_tooltip_GarenW/game_spell_tooltip_GarenW): "Garen gains an additional 20%
    // value from bonus Armor and Magic Resist" - wired up as soon as W has at least 1 rank, in
    // CharScripts.CharScriptGaren.OnLevelUpSpell, and implemented by Buffs.GarenWPassive below.
    // ACTIVE: for a few seconds, Garen reduces incoming damage by a flat % and gains tenacity.
    //   Effect1 = passive % of bonus Armor/MR granted (20/20/20/20/20) - see Buffs.GarenWPassive
    //   Effect2 = active %% incoming damage reduction (30/30/30/30/30)
    //   Effect3 = 75 - not referenced by the 4.20 tooltip text found on disk; left unused
    //   Effect4 = active duration in seconds (2/3/4/5/6)
    //   Effect5 = 20 - not referenced by the 4.20 tooltip text found on disk; left unused
    //   Cooldown1-5 = 24/23/22/21/20
    // The 30% crowd-control (tenacity) duration reduction granted by the active is stated directly
    // in the tooltip text but isn't backed by its own Effect field in the .ini (closest candidate,
    // Effect5=20, doesn't match); hardcoded to 0.30f per the ground-truth tooltip rather than read
    // from Spell.Data.
    public class GarenW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (target == owner)
            {
                if (myHp < 0.45f) return true;
                if (myHp < 0.70f)
                {
                    foreach (var enemy in Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.GetUnitsInArea(
                        owner, owner.Position3D, 700f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
                    {
                        if (enemy is Champion && !enemy.Stats.IsDead) return true;
                    }
                }
                return false;
            }
            if (target is Champion c)
            {
                return myHp < 0.75f && System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 450f;
            }
            return false;
        }
        private const float ActiveTenacity = 0.30f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            SpellFXOverrideSkins = new[] { "SteellegionGaren" }
        };

        internal static string AvatarFadeEffect(AttackableUnit unit) =>
            GetSkinID(unit) == 1 ? "garen_skin01_w_avatar_fade.troy" : "garen_base_w_avatar_fade.troy";

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float damageReduction = spell.Data.Effect2Amount[rank] / 100f;
            float duration = spell.Data.Effect4Amount[rank];

            var cas = new EffectEmitter("Garen", "garen_base_w_cas.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection, lifetime: 1.5f);
            SpecialEffectService.SpawnFx([cas], owner.NetId);

            AddBuff(owner, owner, new Buffs.GarenW(damageReduction, ActiveTenacity), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true);
        }
    }
}

namespace Buffs
{
    // Courage's active damage-reduction/tenacity window.
    public class GarenW : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenW",
            BuffTextureName = "Garen_Courage.dds",
        };

        private readonly float damageReduction;
        private readonly float tenacity;

        private EffectEmitter avatar;
        private EffectEmitter shoulderLeft;
        private EffectEmitter shoulderRight;
        private EffectEmitter buffGlow;

        public GarenW(float damageReduction = 0, float tenacity = 0)
        {
            this.damageReduction = damageReduction;
            this.tenacity = tenacity;
        }

        public override void OnActivate()
        {
            avatar = new EffectEmitter("Garen", "garen_base_w_avatar.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection);
            // No "l_shoulder"/"r_shoulder" bone appears anywhere in Garen's data; bind to root rather
            // than an unverified bone name so the particle still attaches to the unit.
            shoulderLeft = new EffectEmitter("Garen", "garen_base_w_shoulder_l.troy", owner, owner, owner,
                boneName: "", flags: FXFlags.BindDirection);
            shoulderRight = new EffectEmitter("Garen", "garen_base_w_shoulder_r.troy", owner, owner, owner,
                boneName: "", flags: FXFlags.BindDirection);
            buffGlow = new EffectEmitter("Garen", "garen_base_w_buff.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([avatar, shoulderLeft, shoulderRight, buffGlow], owner.NetId);

            SetBuffToolTipVar(1, damageReduction * 100f);
            SetBuffToolTipVar(2, tenacity * 100f);
        }

        public override void OnUpdateStats()
        {
            IncPercentPhysicalReduction(owner, damageReduction);
            IncPercentMagicReduction(owner, damageReduction);
            owner.Stats.Tenacity.IncPercentBonus(tenacity);
        }

        public override void OnDeactivate(bool expired)
        {
            avatar?.SetToRemove();
            shoulderLeft?.SetToRemove();
            shoulderRight?.SetToRemove();
            buffGlow?.SetToRemove();

            var fade = new EffectEmitter("Garen", Spells.GarenW.AvatarFadeEffect(owner), owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection, lifetime: 1f);
            SpecialEffectService.SpawnFx([fade], owner.NetId);
        }
    }

    // Courage's passive (game_buff_tooltip_GarenW/game_spell_tooltip_GarenW): "Garen gains an
    // additional 20% value from bonus Armor and Magic Resist", active continuously once W has at
    // least 1 rank (wired from CharScripts.CharScriptGaren.OnLevelUpSpell, not only after the
    // active is first cast). This is a straight 4.20 rework of the old on-kill stacking passive -
    // there is no kill-based stacking any more.
    //   Effect1 = 20 (constant across all 5 ranks in Spells/GarenW.ini) = % of BONUS Armor/MR granted
    // NOTE: the engine's Armor/MagicResist stat (GameObjects.Stats.BaseStats.ResistStat) only
    // exposes a combined Total, not a bonus-only component (unlike e.g. ADStat/RangeStat, which do
    // expose TotalBonus) and there's no public "bonus armor" API in GameServerLib.Services either.
    // Bonus is therefore computed here as Total minus the unit's own base Armor/MR at its current
    // level, replicated from the exact per-level growth formula GameServerLib's Stats.LevelUp uses
    // (CharData.Armor/SpellBlock plus the per-level growth curve) - this should match engine-side
    // base values exactly, short of an engine change exposing TotalBonus for these two stats.
    public class GarenWPassive : BuffScript
    {
        private const float BonusPercent = 0.20f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenWPassive",
            BuffTextureName = "Garen_CommandingPresence.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            int level = GetLevel((ObjAIBase)owner);

            float baseArmor = owner.CharData.Armor + owner.CharData.ArmorPerLevel * GrowthAtLevel(level);
            float baseMagicResist = owner.CharData.SpellBlock + owner.CharData.SpellBlockPerLevel * GrowthAtLevel(level);

            float bonusArmor = System.Math.Max(0f, owner.Stats.Armor.Total - baseArmor);
            float bonusMagicResist = System.Math.Max(0f, owner.Stats.MagicResist.Total - baseMagicResist);

            IncFlatArmorMod(owner, bonusArmor * BonusPercent);
            IncFlatSpellBlockMod(owner, bonusMagicResist * BonusPercent);
        }

        // Mirrors GameServerLib.GameObjects.Stats.Stats.LevelUp's non-linear stat growth curve
        // (levelUpModifier = (0.65 + 0.035*i) summed for each level up from 1 to `level`).
        private static float GrowthAtLevel(int level)
        {
            float growth = 0f;
            for (int i = 2; i <= level; i++)
            {
                growth += 0.65f + 0.035f * i;
            }
            return growth;
        }
    }
}
