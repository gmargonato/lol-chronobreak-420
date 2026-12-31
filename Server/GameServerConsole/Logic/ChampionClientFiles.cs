#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Small client data changes the champion scripts rely on: Lux's E recast gets its own icon and tooltip and its
    /// range ring is lifted out of the ground, Amumu's Q shows a charge count, and Katarina's W daggers fly inside its
    /// real range. Running it again changes nothing.
    /// </summary>
    public static class ChampionClientFiles
    {
        private const int Vec3TenthsSection = 6;
        private const int Vec3FloatSection = 7;
        private const string LuxTooltip = "game_spell_tooltip_LuxLightstrikeToggle";
        private const string LuxTooltipSource = "game_spell_tooltip_LuxLightStrikeKugel";

        public static void Sync(string client)
        {
            string data = Path.Combine(client, "DATA");
            Update(Path.Combine(data, "Spells", "BandageToss.inibin"), BandageCharges);
            Update(Path.Combine(data, "Spells", "LuxLightstrikeToggle.inibin"), LuxRecast);
            Update(Path.Combine(data, "Particles", "LuxLightstrike_tar_green.troybin"), LuxRing);
            Update(Path.Combine(data, "Particles", "LuxLightstrike_tar_red.troybin"), LuxRing);
            Update(Path.Combine(data, "Particles", "katarina_W_cas.troybin"), KatarinaDaggers);
            Update(ClientText.MenuFile(client), LuxText);
            Update(ClientText.MenuFile(client), RyzeText);
        }

        private static void Update(string path, Func<byte[], byte[]> change)
        {
            if (!File.Exists(path))
            {
                return;
            }
            byte[] current = File.ReadAllBytes(path);
            byte[] updated = change(current);
            if (!current.SequenceEqual(updated))
            {
                File.WriteAllBytes(path, updated);
            }
        }

        /// <summary>The client only draws a charge count on a spell that has a maximum.</summary>
        public static byte[] BandageCharges(byte[] spell)
        {
            var file = InibinFile.Read(spell);
            file.Set(InibinFile.Hash("SpellData", "MaxAmmo"), "2");
            return file.Write();
        }

        /// <summary>The recast has the same icon and tooltip as the throw. The light mark it leaves is a clear second icon.</summary>
        public static byte[] LuxRecast(byte[] spell)
        {
            var file = InibinFile.Read(spell);
            foreach (string key in new[] { "InventoryIcon", "InventoryIcon1", "InventoryIcon2" })
            {
                file.Set(InibinFile.Hash("SpellData", key), "LuxIlluminatingFraulein.dds");
            }
            file.Set(InibinFile.Hash("SpellData", "DynamicTooltip"), LuxTooltip);
            return file.Write();
        }

        /// <summary>
        /// The ring lies 100 units below its effect, made for an orb in the air. The server places effects on the
        /// ground, which buries it. It also becomes as wide as the zone (350, not 300).
        /// </summary>
        public static byte[] LuxRing(byte[] effect)
        {
            var file = InibinFile.Read(effect);
            file.SetRaw(Vec3FloatSection, InibinFile.Hash("teamring", "p-postoffset"), Vec3(0f, 10f, 0f));
            file.SetRaw(Vec3FloatSection, InibinFile.Hash("teamring", "p-scale"), Vec3(350f, 0f, 0f));
            return file.Write();
        }

        /// <summary>
        /// The dagger ring is 217 wide, 65 off centre and was drawn 1.6 times as large, past the 375 the spell hits.
        /// </summary>
        public static byte[] KatarinaDaggers(byte[] effect)
        {
            var file = InibinFile.Read(effect);
            foreach (string mesh in new[] { "Dagger_Mesh", "DaggerMesh_Pirate", "DaggerMesh_Sand", "Dagger_Cyber", "Dagger_Mesh_XMas" })
            {
                uint scale = InibinFile.Hash(mesh, "p-scale");
                if (file.GetRaw(Vec3TenthsSection, scale) != null)
                {
                    file.SetRaw(Vec3TenthsSection, scale, new byte[] { 12, 15, 12 }); // 1.2, 1.5, 1.2
                }
            }
            return file.Write();
        }

        private static byte[] Vec3(float x, float y, float z) =>
            new[] { x, y, z }.SelectMany(BitConverter.GetBytes).ToArray();

        /// <summary>Adds the recast's tooltip after the throw's. Every other byte is kept.</summary>
        public static byte[] LuxText(byte[] menu)
        {
            string text = Encoding.Latin1.GetString(menu);
            int source = text.IndexOf($"tr \"{LuxTooltipSource}\"", StringComparison.Ordinal);
            int end = source < 0 ? -1 : text.IndexOf('\n', source);
            if (end < 0 || text.Contains($"tr \"{LuxTooltip}\"", StringComparison.Ordinal))
            {
                return menu;
            }
            string newLine = text[end - 1] == '\r' ? "\r\n" : "\n";
            return Encoding.Latin1.GetBytes(text.Insert(end + 1,
                $"tr \"{LuxTooltip}\" = \"<titleLeft>Lucent Singularity</titleLeft><titleRight>[@Hotkey@]</titleRight>" +
                $"<mainText>Activate again to detonate the zone.</mainText>\"{newLine}"));
        }

        /// <summary>Updates Ryze's tooltips to reflect the custom combo mechanics and pre-4.19 Q base damage.</summary>
        public static byte[] RyzeText(byte[] menu)
        {
            string text = Encoding.Latin1.GetString(menu);
            string newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            text = ReplaceOrAppendTr(text, newLine, "game_character_passiveDescription_Ryze",
                "When Ryze casts a spell, all other spells have their cooldown reduced by 1 second. Casting Rune Prison (W) or Spell Flux (E) grants 1 Rune stack (max 2, lasts 4s) and resets Overload (Q). Casting Overload consumes all stacks; at 2 stacks Ryze gains +25% Movement Speed for 2 seconds.");
            text = ReplaceOrAppendTr(text, newLine, "game_spell_tooltip_Overload",
                "<titleLeft>Overload</titleLeft><titleRight>Level @Level@ [@Hotkey@]</titleRight><subtitleLeft>@Cost@ Mana</subtitleLeft><subtitleRight>@Cooldown@ sec Cooldown</subtitleRight><mainText><font color='#FF9900'>Active: </font>Deals @Effect1Amount@ <font color='#99FF99'>(+@CharAbilityPower@)</font> plus @Effect3Amount@% of Ryze's maximum Mana <font color='#44DDFF'>(+@f1@)</font> in magic damage.<br><br><font color='#FF9900'>Flux Combo: </font>Consumes Spell Flux's mark on the target to deal 30% bonus magic damage (the Magic Resist shred remains).<br><font color='#FF9900'>Rune Discharge: </font>Consumes all Rune stacks. At 2 stacks, grants +25% Movement Speed for 2 seconds.<br><br><font color='#FF9900'>Passive: </font>Gains @Effect2Amount@% Cooldown Reduction.</mainText>");
            text = ReplaceOrAppendTr(text, newLine, "game_spell_tooltip_RunePrison",
                "<titleLeft>Rune Prison</titleLeft><titleRight>Level @Level@ [@Hotkey@]</titleRight><subtitleLeft>@Cost@ Mana</subtitleLeft><subtitleRight>@Cooldown@ sec Cooldown</subtitleRight><mainText>Roots the enemy for @Effect1Amount@ second(s), dealing @Effect2Amount@<font color='#99FF99'> (+@CharAbilityPower@)</font> plus @Effect3Amount@% of Ryze's maximum Mana <font color='#44DDFF'>(+@f1@)</font> in magic damage.<br><br><font color='#FF9900'>Flux Combo: </font>Consumes Spell Flux's mark on the target to increase the root duration by 0.5 seconds (the Magic Resist shred remains).<br><br>Grants 1 Rune stack and resets Overload's cooldown.</mainText>");
            text = ReplaceOrAppendTr(text, newLine, "game_spell_tooltip_SpellFlux",
                "<titleLeft>Spell Flux</titleLeft><titleRight>Level @Level@ [@Hotkey@]</titleRight><subtitleLeft>@Cost@ Mana</subtitleLeft><subtitleRight>@Cooldown@ sec Cooldown</subtitleRight><mainText>Unleashes a fast orb that bounces to enemies or Ryze up to 5 times (7 during Desperate Power).<br><br>Each bounce deals @Effect1Amount@ <font color='#99FF99'>(+@CharAbilityPower@)</font> plus @Effect3Amount@% of Ryze's maximum Mana <font color='#44DDFF'>(+@f1@)</font> magic damage, reduces Magic Resist by @Effect2Amount@ for 5 seconds, and marks the target with Spell Flux.<br><br>Grants 1 Rune stack and resets Overload's cooldown.</mainText>");
            text = ReplaceOrAppendTr(text, newLine, "game_spell_tooltip_DesperatePower",
                "<titleLeft>Desperate Power</titleLeft><titleRight>Level @Level@ [@Hotkey@]</titleRight><subtitleLeft>No Cost </subtitleLeft><subtitleRight>@Cooldown@ sec Cooldown</subtitleRight><mainText>Channels immense arcane power gaining @Effect2Amount@% Spell Vamp and @Effect4Amount@ Movement Speed. Spells deal 50% area of effect damage for @Effect3Amount@ seconds.<br><br><font color='#FF9900'>Combo Overdrive: </font>While active, Spell Flux bounces 2 extra times (7 total) and Overload's splash spreads Spell Flux to nearby enemies.</mainText>");
            text = ReplaceOrAppendTr(text, newLine, "game_buff_tooltip_DesperatePower",
                "<titleLeft>Desperate Power</titleLeft><mainText>Ryze gains bonus Spell Vamp, Movement Speed, and all of his spells deal AoE damage. Spell Flux bounces 7 times and Overload's splash spreads Spell Flux.</mainText><postScriptLeft>Source: @SourceName@</postScriptLeft>");
            text = ReplaceOrAppendTr(text, newLine, "game_buff_tooltip_SpellFlux",
                "<titleLeft>Spell Flux (MR Shred)</titleLeft><mainText>This unit's Magic Resist is reduced.</mainText><postScriptLeft>Source: @SourceName@</postScriptLeft>");
            text = ReplaceOrAppendTr(text, newLine, "game_buff_tooltip_RyzeFluxMark",
                "<titleLeft>Spell Flux Mark</titleLeft><mainText>Marked for combo empowerment: Ryze's Overload deals +30% damage, or Rune Prison roots for +0.5s. Consumed on hit.</mainText><postScriptLeft>Source: @SourceName@</postScriptLeft>");
            text = ReplaceOrAppendTr(text, newLine, "game_buff_tooltip_RyzeRuneCharge",
                "<titleLeft>Rune Charge</titleLeft><mainText>Casting Overload at 2 stacks discharges them for +25% Movement Speed for 2 seconds.</mainText>");
            text = ReplaceOrAppendTr(text, newLine, "game_buff_tooltip_RyzeRuneHaste",
                "<titleLeft>Rune Discharge</titleLeft><mainText>+25% Movement Speed.</mainText>");
            return Encoding.Latin1.GetBytes(text);
        }

        private static string ReplaceOrAppendTr(string text, string newLine, string key, string value)
        {
            string line = $"tr \"{key}\" = \"{value}\"";
            string prefix = $"tr \"{key}\"";
            int start = text.IndexOf(prefix, StringComparison.Ordinal);
            if (start >= 0)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0)
                {
                    return text[..start] + line;
                }
                int trimEnd = end > start && text[end - 1] == '\r' ? end - 1 : end;
                return text[..start] + line + text[trimEnd..];
            }
            string separator = text.EndsWith('\n') ? "" : newLine;
            return text + separator + line + newLine;
        }
    }
}
