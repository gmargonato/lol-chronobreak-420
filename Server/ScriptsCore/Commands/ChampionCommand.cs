using System;
using System.Collections.Generic;
using System.Linq;

namespace Commands;

public class ChampionCommand(CommandManager commandManager) : CommandBase(commandManager)
{
    public override string Command => "champion";
    public override string Syntax => $"{Command} <championName> [skinId]";

    public override void Execute(Champion champion, int clientId, bool hasReceivedArguments, string arguments = "")
    {
        var tokens = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2)
        {
            SyntaxError();
            ShowSyntax();
            return;
        }

        int skinId = 0;
        bool skinSpecified = false;
        string rawName;

        // Support multi-word champion names (e.g. "!champion lee sin 4" or "!champion dr mundo").
        if (tokens.Length >= 3 && int.TryParse(tokens[^1], out int parsedSkin))
        {
            skinId = parsedSkin;
            skinSpecified = true;
            rawName = string.Join(" ", tokens[1..^1]);
        }
        else
        {
            rawName = string.Join(" ", tokens[1..]);
        }

        if (!ApiHandlers.TryResolveChampion(rawName, out string canonicalId, out IReadOnlyList<string> suggestions))
        {
            string hint = suggestions.Count > 0
                ? $" Did you mean: {string.Join(", ", suggestions)}?"
                : string.Empty;
            Error($"Unknown champion '{rawName}'.{hint}");
            ShowSyntax();
            return;
        }

        var validSkins = ApiHandlers.GetValidChampionSkins(canonicalId);
        if (skinSpecified && !validSkins.Contains(skinId))
        {
            Error($"Invalid skin {skinId} for {canonicalId}. Valid skins: {string.Join(", ", validSkins)}.");
            return;
        }

        if (!champion.SwapChampion(canonicalId, skinId))
        {
            Error($"Failed to load champion data for '{canonicalId}'.");
            return;
        }

        string skinLabel = skinId > 0 ? $" (Skin {skinId})" : string.Empty;
        byte points = champion.Experience.SpellTrainingPoints.TrainingPoints;
        string pointLabel = points == 1 ? "skill point" : "skill points";
        Info($"Swapped to {canonicalId}{skinLabel} — Lv {champion.Experience.Level}, {points} {pointLabel} refunded.");
    }
}
