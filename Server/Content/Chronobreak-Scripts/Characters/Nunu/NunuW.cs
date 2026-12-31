using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace Spells
{
    // Blood Boil (4.20): grants Nunu and a target ally bonus Attack Speed and Movement Speed.
    // BloodBoil.ini: TargettingType=1 (SelectionPreference=friend), TextFlags includes AffectFriends
    // and NotAffectSelf is NOT set, so a bot can self-target this with no ally around.
    //
    // The CBProject-Converted version hardcoded its own Effect1/Effect2 arrays that don't match
    // BloodBoil.ini at all (e.g. 25%/35%/45%/55%/65% Attack Speed instead of the real 25/30/35/40/45)
    // and a fixed 15s buff duration instead of the data-driven 12s (Effect3). Overridden here to
    // read straight from spell data.
    public class BloodBoil : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override bool? BotHelpsAllies => true;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target.Team != owner.Team || target is not Champion) return false;
            if (HasBuff(target, nameof(Buffs.BloodBoil))) return false;
            if (owner.Stats.ManaPoints.Total > 0 && owner.Stats.CurrentMana < owner.Stats.ManaPoints.Total * 0.25f)
            {
                return false;
            }
            foreach (var u in GetUnitsInArea(owner, target.Position3D, 1000f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectTurrets, default, true))
            {
                if (!u.Stats.IsDead) return true;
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

            // Effect1 = Attack Speed %, Effect2 = Movement Speed %, Effect3 = duration (seconds).
            // The ini stores whole percentages (25 = 25%); the stat mods take fractions.
            float attackSpeedPercent = data.Effect1Amount[rank] / 100f;
            float moveSpeedPercent = data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank];

            AddBuff(owner, target, new Buffs.BloodBoil(attackSpeedPercent, moveSpeedPercent), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true);
            if (target != owner)
            {
                AddBuff(owner, owner, new Buffs.BloodBoil(attackSpeedPercent, moveSpeedPercent), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true);
            }
        }
    }
}

namespace Buffs
{
    public class BloodBoil : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "l_hand", "r_hand" },
            AutoBuffActivateEffect = new[] { "bloodboil_buf.troy", "bloodboil_buf.troy" },
            BuffName = "Blood Boil",
            BuffTextureName = "Yeti_YetiSmash.dds",
        };

        private readonly float attackSpeedPercent;
        private readonly float moveSpeedPercent;

        public BloodBoil(float attackSpeedPercent = default, float moveSpeedPercent = default)
        {
            this.attackSpeedPercent = attackSpeedPercent;
            this.moveSpeedPercent = moveSpeedPercent;
        }

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeedPercent);
            IncPercentMovementSpeedMod(owner, moveSpeedPercent);
        }
    }
}
