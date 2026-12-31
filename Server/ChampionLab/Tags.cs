using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Scripting.CSharp;

namespace ChampionLab;

/// <summary>Lists the playable champions' abilities whose script says nothing to the bots about what they are for (BotIntent).</summary>
internal static class Tags
{
    public static int Check(string root, string content, bool all)
    {
        var world = ScenarioRunner.Boot(content, [new("Annie", "BLUE", "MID")]);
        int missing = 0, spells = 0;
        foreach (var champion in Smoke.Champions(root))
        {
            var data = ContentManager.GetCharData(champion);
            if (data is null)
            {
                Console.WriteLine($"TAG {champion}: no character data");
                missing++;
                continue;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                string name = data.SpellNames[slot];
                var script = Game.ScriptEngine.CreateObject<ISpellScript>("Spells", name, true);
                string where = script?.GetType().Assembly.GetName().Name ?? "none";
                spells++;
                BotIntent? intent = null;
                // A tag that reads the live champion cannot be read here, but it is there.
                bool declared = script?.GetType().GetProperty(nameof(IBotSpellHints.BotIntent))?.DeclaringType is { } type
                    && type.Namespace == "Spells";
                try { intent = (script as IBotSpellHints)?.BotIntent; } catch { }
                if (!declared) missing++;
                if (!declared || all)
                    Console.WriteLine($"TAG {champion} {"QWER"[slot]} {name} [{where}] {(declared ? intent?.ToString() ?? "depends on the moment" : "MISSING")}");
            }
        }
        Console.WriteLine($"TAGS {spells - missing}/{spells} abilities tagged, {missing} missing");
        return missing == 0 ? 0 : 1;
    }
}
