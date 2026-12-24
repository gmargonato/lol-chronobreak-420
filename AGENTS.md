# Working on this project

Rules for every AI agent and contributor. `CLAUDE.md` only imports this file: edit the rules here.

## What this is
A League of Legends 4.20 server (C#, .NET 8) based on [Chronobreak](https://github.com/Shadoukita/Chronobreak), plus a WPF launcher (.NET 9).

| Path | Contents |
| --- | --- |
| `Server/GameServerLib` | Engine: spells, movement, packets. Bot AI is in `Scripting/CSharp/Scripts/Core/GenericBot*.cs` |
| `Server/Content/Chronobreak-Scripts` | Champion scripts in use. They override `CBProject-Converted` |
| `Server/Content/CBProject-Converted` | Older converted scripts, used as the fallback |
| `Server/Content/GameClient` | Game data the server reads |
| `Server/BotRegression` | Regression suite |
| `Launcher`, `Docs`, `Settings`, `tools` | Launcher source, documentation, settings templates, setup script |
| `Client`, `Runtime` | Local only, never committed: game client and built server |

## Git rules
Git is here to protect the code and to undo mistakes. Keep it small and simple.

1. **Two branches only:** `main` (always builds) and `work` (the side worktree). Never create another branch or worktree unless the user asks.
2. **Two folders only:** `Game` is on `main` and is where the user plays. `Game-work`, next to it, is on `work` and is where agents edit.
3. **One agent at a time in `Game-work`.** If `git status` there shows changes you did not make, stop and ask the user.
4. **Start** in `Game-work` with `git merge --ff-only main`. If that fails, unmerged work exists: ask the user.
5. **Finish** by building, running the regression suite and committing on `work`. Do not leave finished work uncommitted.
6. **Deliver when the user agrees:** in `Game`, run `git merge --ff-only work`, rebuild the runtime, then `git push origin main`. `work` is not pushed.
7. Never force-push, rewrite `main`, or discard changes you did not make. To undo a commit, use `git revert`.
8. Never commit `Client`, `Runtime`, logs, build output, personal settings, user names, local paths or secrets. This repository is public.
9. Do not add backup copies or `old`/`v2` files. Git history is the backup.

## Build and test
Run from the root of the folder you are working in.

First time in a worktree (it has no client):

    powershell -ExecutionPolicy Bypass -File tools/setup.ps1 -NoClient

Build the server. Close the match and its server first when building in `Game`:

    dotnet build Server/GameServerConsole/GameServerConsole.csproj -c Debug -o Runtime/Server

Regression suite: see `Server/BotRegression/README.md`.

- Never build into `Game/Runtime/Server` from any folder other than `Game`.
- Bots do not use the game client. A bot match cannot prove that a player's key press, a visual or a HUD change works.
- Say clearly what was built, what was tested and what was not. Do not call something fixed when it was only compiled.
- The user tests champion and gameplay changes. Do not launch the game client unless asked.
