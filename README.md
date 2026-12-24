# LoL Chronobreak 4.20

A server for the League of Legends 4.20 client, with bots that play every role, reworked champion scripts and a launcher. It is a modified version of [Shadoukita/Chronobreak](https://github.com/Shadoukita/Chronobreak), whose history is kept here. The original code is now in the **Server** folder. Changes since December 2026 are by gmargonato.

This is a fan project for learning and preservation. It is not endorsed by or affiliated with Riot Games. League of Legends and its game data belong to Riot Games. **The game client is not included.**

## First setup

You need Windows, the .NET 8 and .NET 9 SDKs, and your own copy of the 4.20 client.

1. Put the client in a folder named **Client**, so that **Client/RADS/solutions/lol_game_client_sln/releases/0.0.1.68/deploy** exists.
2. Run `powershell -ExecutionPolicy Bypass -File tools/setup.ps1`. It creates your settings files and builds the server.

## Play

Double-click **launcher.bat** to edit the lineup and press Play, or **run.bat** to start the saved lineup directly. The launcher script uses .NET 9 SDK watch mode and reopens the launcher after source or layout changes. Press Ctrl+C in its terminal to stop watching. You can also open **Launcher/dist/Launcher.exe** without watch mode. Left-click a seat to play it. Right-click removes its champion, then switches between no champion (a blank gray square) and a random one (`?`), rolled on every Play from champions of that lane. Your summoner spells are remembered per lane in **Settings/LauncherSpells.json**; delete it to restore the defaults. Keep the server console open during play and close it before starting another match.

## Project layout

| Folder | Contents |
| --- | --- |
| Client | Installed 4.20 client (not in this repository) |
| Server | Chronobreak source repository, scripts and game data |
| Launcher | WPF launcher source and published app |
| Runtime | Built server and logs (not in this repository) |
| Settings | Match and server configuration. Only the `.example.json` templates are in this repository |
| tools | Setup script |
| Docs | [Local setup](Docs/LocalSetup.md), [jungle tests](Docs/Jungle.md) and [lane AI](Docs/LanerAI.md) |

## Settings

Edit **Settings/GameInfo.json** for match rules and players. The launcher keeps the original lineup in **GameInfo.json.bak**. Edit **Settings/GameServerSettings.json** for client startup and HUD sync.

If you move the project, update the absolute CONTENT_PATH in the match file and clientLocation in the server settings. The server also stores absolute paths in **Server/Content/GameClient/ContentCache.json**. Rename that cache before restarting to let the server regenerate it.

## Rebuild

Run these commands from the Game folder with the .NET 8 and 9 SDKs installed. Close the relevant program first.

    dotnet publish Launcher\Launcher.csproj -c Release -o Launcher\dist
    dotnet build Server\GameServerConsole\GameServerConsole.csproj -c Debug -o Runtime\Server

The startup script uses **Server/GameServerConsole/bin/Debug/net8.0** as its working directory. If missing, run **dotnet build Server\GameServerConsole\GameServerConsole.csproj -c Debug** first.

## Contributing

[AGENTS.md](AGENTS.md) has the working rules for people and AI agents.

## License

[AGPL-3.0](LICENSE), like the original project. It covers the code, not Riot's game data.
