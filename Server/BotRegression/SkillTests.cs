using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class SkillTests
{
    public static void Run()
    {
        var novice = BotSkill.For(0);
        var intermediate = BotSkill.For(1);
        var expert = BotSkill.For(2);
        That(expert == BotSkill.Expert && expert.ReactionSeconds == 0f && expert.LastHitMargin == 0.98f,
            "Expert keeps immediate reactions and the original last-hit margin.");
        That(novice.ReactionSeconds > intermediate.ReactionSeconds && intermediate.ReactionSeconds > expert.ReactionSeconds,
            "Reaction time improves independently with mastery.");
        That(novice.LastHitMargin < intermediate.LastHitMargin && intermediate.LastHitMargin < expert.LastHitMargin,
            "Last-hit precision increases the margin toward the original expert value.");
        That(novice.Dodge < intermediate.Dodge && intermediate.Dodge < expert.Dodge,
            "Dodge skill improves from novice to expert.");
        ReplaySkillshots(novice, intermediate, expert);
        ReplayCombo(novice, intermediate, expert);
        foreach (var level in new[] { novice, intermediate, expert }) CheckHiddenAndDeadTargets(level);
    }

    private static void ReplaySkillshots(BotSkill novice, BotSkill intermediate, BotSkill expert)
    {
        Vector2 ideal = new(4600f, 4000f);
        var noviceAims = AimSequence(novice, ideal);
        var intermediateAims = AimSequence(intermediate, ideal);
        var expertAims = AimSequence(expert, ideal);
        That(noviceAims.SequenceEqual(AimSequence(novice, ideal)),
            "The same skill and random stream replay identical aim.");
        That(expertAims.All(aim => aim == ideal), "Expert skillshots keep the original aim exactly.");
        That(noviceAims.Zip(intermediateAims).All(pair =>
                Vector2.DistanceSquared(pair.First, ideal) > Vector2.DistanceSquared(pair.Second, ideal))
            && intermediateAims.All(aim => aim != ideal),
            "The same shots have less aiming error at higher accuracy.");
        That(noviceAims.All(aim => Vector2.Distance(aim, new Vector2(4000f, 4000f)) <= 620.001f),
            "Lower accuracy keeps every aimed cast within range.");
        That(noviceAims.SequenceEqual(AimSequence(novice with { Combo = expert.Combo }, ideal)),
            "Changing combo execution leaves skillshot accuracy and its random stream intact.");
    }

    private static Vector2[] AimSequence(BotSkill skill, Vector2 ideal)
    {
        var bot = MakeBot(skill);
        return Enumerable.Range(0, 8).Select(_ => Call<Vector2>(bot, "SkillshotAim", ideal, 620f)).ToArray();
    }

    private static void ReplayCombo(BotSkill novice, BotSkill intermediate, BotSkill expert)
    {
        var target = Blank<Champion>();
        bool[] Sequence(BotSkill skill)
        {
            var bot = MakeBot(skill);
            That(Call<bool>(bot, "ComboReady", target, 15f), "First offensive spell has no combo delay.");
            Invoke(bot, "RememberComboCast", target, 15f);
            return new[] { 15f, 15.3f, 15.6f }.Select(time => Call<bool>(bot, "ComboReady", target, time)).ToArray();
        }

        That(Sequence(novice).SequenceEqual(new[] { false, false, true })
            && Sequence(intermediate).SequenceEqual(new[] { false, true, true })
            && Sequence(expert).All(ready => ready),
            "The same offensive combo allows progressively faster follow-ups at higher skill.");
        That(Sequence(novice).SequenceEqual(Sequence(novice with { Accuracy = expert.Accuracy })),
            "Changing accuracy leaves the combo timing intact.");

        var bot = MakeBot(novice);
        Invoke(bot, "RememberComboCast", target, 15f);
        That(Call<bool>(bot, "ComboReady", Blank<Champion>(), 15f),
            "A different target can receive a first cast during the previous combo.");
        Invoke(bot, "ResetCombo");
        That(Call<bool>(bot, "ComboReady", target, 15f), "Resetting clears the pending combo delay.");
    }

    private static void CheckHiddenAndDeadTargets(BotSkill skill)
    {
        var bot = MakeBot(skill);
        var target = Blank<Champion>();
        Set(target, "Team", TeamId.TEAM_CHAOS);
        Set(target, "Stats", new Stats(new CharData()));
        Set(target, "_visibleByTeam", new Dictionary<TeamId, bool> { [TeamId.TEAM_ORDER] = false });
        var combat = Get<GenericBot.Combat>(bot, "_combat");
        That(!combat.TryOffensiveSpell(0, target), "A hidden target cannot receive a tuned offensive spell.");
        target.SetVisibleByTeam(TeamId.TEAM_ORDER);
        target.Stats.IsDead = true;
        That(!combat.TryOffensiveSpell(0, target), "A dead target cannot receive a tuned offensive spell.");
    }

    private static GenericBot MakeBot(BotSkill skill)
    {
        var owner = Blank<Champion>();
        Set(owner, "Team", TeamId.TEAM_ORDER);
        Set(owner, "Position", new Vector2(4000f, 4000f));
        Set(owner, "BotRole", BotRole.Mid);
        var bot = new GenericBot { Owner = owner };
        Set(bot, "_skill", skill);
        Set(bot, "_mechanics", new Random(921));
        return bot;
    }
}
