using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;

namespace Spells
{
    // Ice Blast (4.20): single-target unit missile, deals magic damage and slows Movement Speed
    // and Attack Speed for a fixed duration.
    //
    // The CBProject-Converted version got the damage (Effect1) and Movement Speed slow (Effect2)
    // right, but hardcoded the Attack Speed slow at a flat -25% (matches Effect3 at every rank, so
    // that part happened to be correct) and the duration at "4" stacks/seconds instead of reading
    // Effect4Amount (3s in 4.20 data). Overridden here to read everything from spell data.
    public class IceBlast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;

            // Effect1 = magic damage, Effect2 = Movement Speed slow %, Effect3 = Attack Speed slow %,
            // Effect4 = slow duration (seconds).
            float damage = data.Effect1Amount[rank];
            // The ini stores whole percentages (20 = 20%); the stat mods take fractions (-0.2 = -20%).
            // Passing -20 here meant -2000% speed, which made the target attack many times a second.
            float moveSlowPercent = -data.Effect2Amount[rank] / 100f;
            float attackSpeedSlowPercent = -data.Effect3Amount[rank] / 100f;
            float duration = data.Effect4Amount[rank];

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL,
                DamageSource.DAMAGE_SOURCE_SPELL, 1, 1, 0, false, false, owner);

            AddBuff(owner, target, new Buffs.IceBlast(moveSlowPercent, attackSpeedSlowPercent), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class IceBlast : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Freeze.troy" },
            BuffName = "Iceblast",
            BuffTextureName = "Yeti_IceBlast.dds",
        };

        private readonly float moveSpeedPercent;
        private readonly float attackSpeedPercent;

        public IceBlast(float moveSpeedPercent = default, float attackSpeedPercent = default)
        {
            this.moveSpeedPercent = moveSpeedPercent;
            this.attackSpeedPercent = attackSpeedPercent;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedPercent);
            IncPercentAttackSpeedMod(owner, attackSpeedPercent);
        }
    }
}
