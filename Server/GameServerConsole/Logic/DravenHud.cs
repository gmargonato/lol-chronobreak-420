using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Chronobreak.GameServerConsole.Logic
{
    // Only enabled for the unpacked English demo. Preserve unrelated localization bytes.
    public static class DravenHud
    {
        public static void Sync(string client, bool wicked)
        {
            string data = Path.Combine(client, "DATA");
            string menu = ClientText.MenuFile(client);
            string spells = Path.Combine(data, "Spells", "Icons2D");
            byte[] bleed = File.ReadAllBytes(Path.Combine(spells, "Darius_Icon_Hemorrhage.dds"));
            var encoding = Encoding.GetEncoding(28591);
            string original = encoding.GetString(File.ReadAllBytes(menu));
            string text = original;
            text = Switch(text, wicked, "game_character_passiveName_Draven",
                "League of Draven",
                "Wicked Blades");
            text = Switch(text, wicked, "game_character_passiveDescription_Draven",
                "Draven gains his fans' Adoration when he catches a Spinning Axe or kills a minion, monster, or tower. Killing enemy champions grants Draven bonus gold based on how much Adoration he has.",
                "Spinning Axe hits and critical basic attacks cause enemies to bleed for 30 + 4 per champion level physical damage over 4 seconds. Further hits add their damage and refresh the bleed. A critical Spinning Axe applies it once.");
            text = Switch(text, wicked, "game_buff_tooltip_DravenPassive",
                "<titleLeft>League of Draven</titleLeft><mainText>Draven gains a stack of Adoration when he catches a Spinning Axe or kills a minion, monster, or tower.<br><br>When Draven kills an enemy champion, he gains @f4@ bonus gold and consumes his Adoration stacks, gaining @f1@ additional gold per stack.<br><br>Draven loses half his Adoration stacks upon death.<br><br><font color='#DDDD77'>Total Gold Earned: @f2@<br>Highest Reward: @f3@</font></mainText>",
                "<titleLeft>Wicked Blades</titleLeft><mainText>Spinning Axe hits and critical basic attacks cause enemies to bleed for 30 + 4 per champion level physical damage over 4 seconds. Further hits add their damage and refresh the bleed. A critical Spinning Axe applies it once.</mainText>");
            text = Switch(text, wicked, "game_buff_tooltip_DravenPassiveStacks",
                "<titleLeft>Adoration</titleLeft><mainText>Welcome to the League of Draven!</mainText><postScriptLeft>Source: @SourceName@</postScriptLeft>",
                "<titleLeft>Wicked Blades</titleLeft><mainText>Draven's Spinning Axes and critical strikes cause enemies to bleed for bonus physical damage over time.</mainText><postScriptLeft>Source: @SourceName@</postScriptLeft>");
            foreach (string folder in new[] { spells, Path.Combine(data, "Characters", "Draven", "HUD", "Icons2D") })
            {
                string icon = Path.Combine(folder, "Draven_passive.dds");
                string backup = icon + ".original";
                byte[] current = File.ReadAllBytes(icon);
                if (!File.Exists(backup))
                {
                    if (!wicked) continue;
                    if (current.SequenceEqual(bleed)) throw new InvalidDataException("Missing original " + icon);
                    File.Copy(icon, backup);
                }
                byte[] face = File.ReadAllBytes(backup);
                if (!current.SequenceEqual(face) && !current.SequenceEqual(bleed))
                    throw new InvalidDataException("Custom icon detected at " + icon);
                byte[] desired = wicked ? bleed : face;
                if (!current.SequenceEqual(desired)) Replace(icon, desired);
            }
            if (text != original) Replace(menu, encoding.GetBytes(text));
        }

        private static string Switch(string text, bool wicked, string key, string normal, string bleed)
        {
            string prefix = "tr \"" + key + "\" = \"";
            string from = prefix + (wicked ? normal : bleed) + "\"";
            string to = prefix + (wicked ? bleed : normal) + "\"";
            if (text.Contains(to)) return text;
            if (!text.Contains(from)) throw new InvalidDataException("Unexpected translation for " + key);
            return text.Replace(from, to);
        }

        private static void Replace(string path, byte[] bytes)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Replace(temp, path, null);
            }
            finally { File.Delete(temp); }
        }
    }
}
