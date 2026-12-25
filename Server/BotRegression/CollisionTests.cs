using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

/// <summary>Who blocks whom: champions walk through lane minions unless CHAMPION_MINION_COLLISION is on.</summary>
internal static class CollisionTests
{
    private sealed class Recorder : AiScript
    {
        public int Bumps;
        public override void OnCollision(AttackableUnit target) => Bumps++;
    }

    public static void Run()
    {
        var saved = Game.Config;
        try
        {
            var config = Blank<Config>();
            Set(typeof(Game), "Config", config);

            Pair<Champion, LaneMinion>(false, "by default a champion and a lane minion");
            EveryoneElseBlocks("by default");

            config.SetGameFeatures(FeatureFlags.EnableChampionMinionCollision, true);
            Pair<Champion, LaneMinion>(true, "with the setting on, a champion and a lane minion");
            EveryoneElseBlocks("with the setting on");
        }
        finally { Set(typeof(Game), "Config", saved); }
    }

    private static void EveryoneElseBlocks(string when)
    {
        Pair<Champion, Champion>(true, $"{when} two champions");
        Pair<Champion, NeutralMinion>(true, $"{when} a champion and a jungle monster");
        Pair<Champion, Minion>(true, $"{when} a champion and a wall segment");
        Pair<LaneMinion, LaneMinion>(true, $"{when} two lane minions");
    }

    private static void Pair<A, B>(bool blocks, string who) where A : ObjAIBase where B : ObjAIBase
    {
        var a = Unit<A>(0);
        var b = Unit<B>(50);
        Bump(a, b, blocks, who);
        Bump(b, a, blocks, who);
    }

    private static void Bump(ObjAIBase unit, ObjAIBase other, bool blocks, string who)
    {
        int events = 0;
        var listener = new object();
        ApiEventManager.OnCollision.AddListener(listener, unit, (_, _) => events++);
        try { unit.OnCollision(other); }
        finally { ApiEventManager.OnCollision.RemoveListener(listener); }

        That(Get<int>(unit, "_moveCollisionsCount") == (blocks ? 1 : 0)
            && Get<Vector2>(unit, "_moveOut") != Vector2.Zero == blocks, $"Pushing: {who} (blocks: {blocks})");
        That(((Recorder)unit.AIScript).Bumps == (blocks ? 1 : 0), $"AI reaction: {who} (blocks: {blocks})");
        That(events == 1, $"Scripts still hear about the contact: {who}");
    }

    private static T Unit<T>(float x) where T : ObjAIBase
    {
        var unit = Blank<T>();
        Set(unit, "Position", new Vector2(x, 0));
        Set(unit, "CollisionRadius", 45f);
        Set(unit, "Stats", new Stats(new CharData { BaseHp = 100 }));
        Set(unit, "Status", StatusFlags.CanMove | StatusFlags.CanMoveEver | StatusFlags.Targetable);
        Set(unit, "AIScript", new Recorder());
        Set(unit, "AutoAttackSpell", Blank<Spell>()); // a jungle monster without a ready attack cannot move
        return unit;
    }
}
