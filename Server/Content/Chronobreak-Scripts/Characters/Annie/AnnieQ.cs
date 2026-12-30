// Annie Q - Disintegrate (patch 4.20)
// Fix vs CBProject-Converted/Spells/Disintegrate.cs:
//  - Damage values corrected to match DATA/Characters/Annie/Spells/Disintegrate.ini
//    (Effect1LevelXAmount: 80/115/150/185/220), the converted script used wrong numbers.
//  - AP ratio corrected to the ini Coefficient (0.8), converted script hardcoded 0.7.
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class Disintegrate : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => 45f + 35f * level + GetFlatMagicDamageMod(owner) * 0.8f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            HasBuff(owner, nameof(Buffs.Pyromania_particle))
                ? Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke
                : Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
            PhysicalDamageRatio = 1f,
            SpellDamageRatio = 1f,
        };
        int[] effect0 = { 80, 115, 150, 185, 220 };
        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID,
            ref HitResult hitResult)
        {
            BreakSpellShields(target);
            int count = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Pyromania_particle));
            if (count >= 1)
            {
                ApplyStun(attacker, target, charVars.StunDuration);
                SpellBuffRemove(owner, nameof(Buffs.Pyromania_particle), owner, 0);
            }
            else
            {
                // The cast that spends the stun does not count towards the next one.
                AddBuff(owner, owner, new Buffs.Pyromania(), 4, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            float tempManaCost = GetPARCost(spell);
            float nextBuffVars_ManaCost = tempManaCost;
            AddBuff(attacker, target, new Buffs.Disintegrate(nextBuffVars_ManaCost), 1, 1, 1, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            ApplyDamage(attacker, target, effect0[level - 1], DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0.8f, 0, false, false, attacker);
            TeamId teamID = GetTeamID_CS(owner);
            int annieSkinID = GetSkinID(owner);
            if (annieSkinID == 5)
            {
                SpellEffectCreate(out _, out _, "DisintegrateHit_tar_frost.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
                SpellEffectCreate(out _, out _, "Disintegrate_hit_frost.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
            }
            else
            {
                SpellEffectCreate(out _, out _, "DisintegrateHit_tar.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
                SpellEffectCreate(out _, out _, "Disintegrate_hit.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
            }
        }
    }
}
namespace Buffs
{
    public class Disintegrate : BuffScript
    {
        float manaCost;
        public Disintegrate(float manaCost = default)
        {
            this.manaCost = manaCost;
        }
        public override void OnActivate()
        {
        }
        public override void OnUpdateActions()
        {
            SpellBuffRemoveCurrent(owner);
        }
        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            // Only Annie's own kill refunds: a turret has no spell to read a cooldown from.
            if (killer == attacker && !IsDead(attacker))
            {
                // 4.20 tooltip: "Mana cost and half the cooldown are refunded if Disintegrate kills the target."
                IncPAR(attacker, manaCost, PrimaryAbilityResourceType.MANA);
                float remainingCooldown = GetSlotSpellCooldownTime(attacker, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (remainingCooldown > 0)
                {
                    SetSlotSpellCooldownTimeVer2(remainingCooldown * 0.5f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, attacker, false);
                }
            }
        }
    }
}
