// Annie W - Incinerate (patch 4.20)
// Fix vs CBProject-Converted/Spells/Incinerate.cs:
//  - Damage values corrected to match DATA/Characters/Annie/Spells/Incinerate.ini
//    (Effect1LevelXAmount: 70/115/160/205/250), converted script used wrong numbers.
//  - AP ratio corrected to the ini Coefficient (0.85), converted script hardcoded 0.75.
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class Incinerate : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => 25f + 45f * level + GetFlatMagicDamageMod(owner) * 0.85f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            HasBuff(owner, nameof(Buffs.Pyromania_particle))
                ? Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear
                : Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.5f,
            SpellDamageRatio = 0.5f,
        };
        int[] effect0 = { 70, 115, 160, 205, 250 };
        private bool willStun;

        public override void SelfExecute()
        {
            willStun = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Pyromania_particle)) > 0;
            if (willStun)
            {
                SpellBuffRemove(owner, nameof(Buffs.Pyromania_particle), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.Pyromania(), 4, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID,
            ref HitResult hitResult)
        {
            BreakSpellShields(target);
            ApplyDamage(attacker, target, effect0[level - 1], DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0.85f, 0, false, false, attacker);
            if (willStun)
            {
                ApplyStun(attacker, target, charVars.StunDuration);
            }
            TeamId teamID = GetTeamID_CS(owner);
            int annieSkinID = GetSkinID(owner);
            if (annieSkinID == 5)
            {
                SpellEffectCreate(out _, out _, "Incinerate_buf_frost.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
            }
            else
            {
                SpellEffectCreate(out _, out _, "Incinerate_buf.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, default, default, false, false);
            }
        }
    }
}
