# Bot regressions

From the Game folder in PowerShell, run the following with the .NET 9 SDK and .NET 8 runtime.

    $out = Join-Path $env:TEMP "ChronobreakBotRegression"
    dotnet build Server/BotRegression --artifacts-path $out -p:NuGetAudit=false
    if ($LASTEXITCODE -eq 0) { dotnet "$out/bin/BotRegression/debug/BotRegression.dll" }

The console suite references the server library and the converted AI scripts (for the minion script) directly. Its fixtures run sequentially because the engine has global state. All build artifacts go to the temporary directory. No match, client, console server or published runtime is needed.

## Wave 7 comparison

The pre-extraction run captured 104 assertions, including the destination, target and order kind at the engine callback. Each subsequent module ran the same scenarios. The single support entry point replaces two separate missing-lane probes, so the combined suite has one fewer assertion for the same decisions. A neutral personality keeps the support variety fixture independent of the bot's random draw.

The original timing, targeting, role values and first-clear order are the baseline. Intentional changes include independent random streams, discarding stale paths, hit locks and transient actions across death, and resetting map geometry between games. Set `BOT_MATCH_SEED` to a signed 32-bit integer to replay bot choices for the same champion network IDs and inputs. The server logs the seed when it creates the game. This does not seed unrelated engine randomness.

## Later behavior changes

The suite also checks action priority and interruption, profile and mechanical skill variation, champion-specific spell policies, memory and team objectives. The five custom kits cover Garen, Ashe, Katarina, Malphite and Janna. Other champions use the generic kit. A missing lane path still requires safe support spacing. The bot discards hidden farming targets and only discounts enemy burst for cooldowns it witnessed. Objective preparation starts up to 40 seconds before a known spawn. Only confirmed participants can satisfy the rally threshold.

The fixtures use simulated engine state and intercept orders. They do not verify client movement, spell effects, live match balance or the installed runtime.

## Reproduction and tuning

The optional `BOT_TUNING_FILE` environment variable points to a JSON file read at match initialization. Omitted properties keep their defaults. For example, this changes the switch margin and the ADC chase distance.

    { "switchMargin": 6, "roles": { "Adc": { "chaseReach": 250 } } }

Aimed attacks miss on purpose by skill level. The chances are listed for levels 0, 1 and 2, and the margin is how far past the hit width such a shot goes.

    { "aimMistakeChance": [0.15, 0.08, 0.04], "aimMistakeMargin": 60 }

Laners also fumble a share of their last hits on purpose, early or late, decided once per minion. The chances are for levels 0, 1 and 2.

    { "lastHitMistakeChance": [0.12, 0.07, 0.03] }

[BotSettings](../GameServerLib/Configs/BotSettings.cs) defines accepted keys, ranges and validation. Invalid settings fail at startup. For a future authorized match, record `BOT_MATCH_SEED` and the tuning file alongside the roster. The `Chronobreak.GameServer.BotTrace` logger records activity and objective events. Debug logging includes selected, unavailable and lower-priority proposals.
