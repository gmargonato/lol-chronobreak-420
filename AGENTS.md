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

1. **Two primary branches:** `main` (always builds, playable) and `sandbox` (the staging worktree). Never create permanent extra branches unless the user asks.
2. **Two folders only:**
   - `Game-Main` (on `main`) is the **only** folder the user opens. It holds the single `Client`, `Settings`, `Launcher`, and `Docs` (source of truth).
   - `Game-Sandbox` (on `sandbox`), next to it, is the AI build/test desk (no `Client`, no `Settings`, never open its Launcher).
3. **One Launcher only:** The Launcher in `Game-Main` has a **Main / Sandbox** dropdown next to **PLAY**. Both modes read `Game-Main/Settings/GameInfo.json` and `GameServerSettings.json`. Both play Map 11 (`"map": 11`), the reworked Summoner's Rift; Map 1 is no longer played, so build and test for Map 11. Optional local overrides for Sandbox (such as another map) live in `Game-Main/Settings/Sandbox.json` (passed via `--map`).
4. **Docs stay on `main`:** Plans, audits, and roadmaps under `Docs/` must land on `main` so they are never stranded only in `Game-Sandbox`.
5. **Parallel agents:** Keep `Game-Main` untouched while working. If multiple agents work on separate fronts in parallel, coordinate before editing `Game-Sandbox`; if `git status` there shows changes you did not make, stop and ask the user.
6. **Start** in `Game-Sandbox` with `git merge --ff-only main`. If that fails, unmerged work exists: ask the user.
7. **Finish** by building (`tools/deploy.ps1`, which writes `build-info.txt`), running the regression suite, and committing on `sandbox`. Do not leave finished work uncommitted.
8. **Deliver when the user agrees:** in `Game-Main`, run `git merge --ff-only sandbox`, run `tools/deploy.ps1` if server code or data changed, then `git push origin main`. `sandbox` is not pushed.
9. Never force-push, rewrite `main`, or discard changes you did not make. To undo a commit, use `git revert`.
10. Never commit `Client`, `Runtime`, logs, build output, personal settings, user names, local paths or secrets. This repository is public.
11. Do not add backup copies or `old`/`v2` files. Git history is the backup.

## Keep it clean
- `Runtime` holds only `Server`, `Server-previous` and `Logs`. `tools/deploy.ps1` keeps one previous build and 7 days of server logs.
- Do not make other backups (`Server-backup-*`, `*.before-*`, `*.bak`). To undo a bad build, run `tools/deploy.ps1 -Restore`. For older versions, use Git history.
- Put test builds, scripts and outputs in a temporary folder outside the project, and delete them when the task is done.
- If you turn on packet logging (`LOG_IN_PACKETS`, `LOG_OUT_PACKETS`), turn it off and delete its `InPackets` and `OutPackets` files afterwards.
- Never delete `Client`, `Settings`, or anything you did not create without asking the user.

## Build and test
Run from the root of the folder you are working in.

First time in a worktree (it has no client):

    powershell -ExecutionPolicy Bypass -File tools/setup.ps1 -NoClient

Build the server into `Runtime/Server`. It refuses to run while that server is open:

    powershell -ExecutionPolicy Bypass -File tools/deploy.ps1

Regression suite: see `Server/BotRegression/README.md`.

- Never build into `Game/Runtime/Server` from any folder other than `Game`, and always use `tools/deploy.ps1` there.
- Bots do not use the game client. A bot match cannot prove that a player's key press, a visual or a HUD change works.
- Say clearly what was built, what was tested and what was not. Do not call something fixed when it was only compiled.
- Before champion work, read `Docs/CHAMPIONS.md` in `Game-Main` (rules, custom abilities, state of each champion). Update the champion's entry afterwards.
- The user tests champion and gameplay changes. Do not launch the game client unless asked.
