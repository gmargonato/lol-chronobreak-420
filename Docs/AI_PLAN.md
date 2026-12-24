# AI development plan

Updated 2026-12-23. The launcher runs the current build. Next: work through the list below.

## Design

- **Baseline:** what every bot knows regardless of role (`GenericBot.Baseline.cs`: recall sense, shopping, potions, getting unstuck, travelling along the lane).
- **Role layer:** the job of each role on top of it (lane, support, jungle).
- Bots only use what a player could see.
- Test the AI, not champions: Nunu for top, mid and jungle, Draven with Taric for bot lane.

## Already done

Do not redo these. Code: `Server/GameServerLib/Scripting/CSharp/Scripts/Core/`.

- The earlier foundation: personalities, skill levels, champion kits, memory, wards, ganks, objectives and action priorities.
- Recalls need a reason, and bots walk home when already close to base.
- Laners and supports follow the lane instead of crossing the jungle.
- Wards use more brushes, river first, and avoid recent ones.
- Bots prepare last hits early, poke, trade and use potions. Ally buffs are no longer cast at enemies.
- The support follows its ADC onto a target, helps siege tanked turrets when uncontested, and no longer triggers peel panic on a fleeing low-HP enemy.
- Blocked bots step around champions, minions and walls.
- **Turret & structure sieging:** Fixed the `Orbwalk` 30-unit standoff dead zone that froze both melee and ranged bots in front of towers (`OrderType.Stop`), added siege hysteresis across the 1-tick gap when a turret swaps minion targets, switched close turret sieges to direct `AttackTo` (continuous full attack speed, including base turrets, inhibitors, and Nexus), stopped ward trips from interrupting active sieges, and handled minion last-hits during sieges without retreating 900 units.
- **Skillshot aim (`GenericBot.Aim.cs`):** exact intercept from a per-spell shot profile (script hint `BotShot` where the data describes the wrong spell), no clamped or blocked shots, ally casts only with positive evidence (`BotHelpsAllies` for areas and dual-purpose spells), and one deliberate-miss chance per skill level (15 / 8 / 4 %). A new champion script needs `BotShot` when its wrapper spell launches a child spell or applies damage from a timer.
- **Combat & finishing kills:** Removed the terrain-walkability check (`HasLineOfPath`) that blocked wide AoE/cone/direction skillshots in open lanes; clamped aimed casts inside `spell.CastRange`; fixed `TryTradeWindow` aborting long-range poke spells before cast; fixed `Self` toggle spells toggling off mid-fight (via engine `Toggle` and buff `SpellToggleSlot`); fixed `DoAllIn` standing still between autos so bots chase fleeing targets along their predicted path; scaled `KillCheck` enemy response to `timeToKill` (and discounted fleeing targets); added immediate retaliation when directly attacked; extended trades that are decisively winning; stopped premature 55–59 % HP "losing lane" recalls and 70–100 % HP flees; and added ward-proximity hysteresis.

Headless 9-minute 5v5 comparison (same seed `1001`, `aiBuffs` on):

| Metric | Standard (before -> after) | Mixed roster (before -> after) |
|---|---|---|
| Champion deaths (kills) | 0 -> 2 | 1 -> 4 (10 in 13 min) |
| Turret-targeting ticks | 48 -> 717 | 10 -> 1188 (outer down, inner to 636 HP) |
| Frozen siege windows | common | 0 (verified across 13-min match) |
| All-in ticks | 7 -> 13 | 3 -> 22 |
| Quick mode switches (<2 s) | 192 -> 198 (`Ward->Lane` 40 -> <16) | 250 -> 204 (`Ward->Lane` 54 -> 18) |

Tested `aiBuffs` off vs on in the mixed 5v5: `aiBuffs` was not the main cause of low kills; fixing chase-orbwalking, `KillCheck` time-to-kill scaling, spell-casting blockers, retaliation, and premature flees/recalls resolved it.

## Next

1. **Further tune mid/late combat and jungler gank conversion.** Lane kills and tower pushes now happen reliably (1–4 kills by 9:00, 10 kills and inner turret down by 13:00), and real `<0.5 s` mode-switch indecision is down (`Ward->Lane` 54 -> 5 sub-0.5s), though some brief `Fight -> Lane` flips still occur around `_withdrawUntil` and `TryJoinAllyEngage`.
2. **Blue ADC and support stuck near the inhibitor.** Never reproduced. Needs a game time from a real match.
3. **Jungler check.** In one 5v5 it cleared fewer camps than before (43 against 54 by 13:00) and ganked more (18 against 10). Decide whether that is acceptable.
4. **After the lane phase.** Supports now transition to post-lane cleanly once outer turrets fall (observed at 11:16 in 13-min match), and laners push through inner and inhibitor turrets; group fights, rotations, and Dragon/Baron still need longer 20–25 min headless observation.

## Playtest checklist

Add bots in the launcher first: the saved lineup had none on 2026-12-23. Write down the game time of anything odd.

- [ ] Blue ADC and support leave base cleanly, at the start and after recalling together.
- [ ] Mid stands steadily at the enemy turret.
- [ ] A bot goes for the kill when you drop below 30 % health.
- [ ] As ADC, your support keeps good spacing, stuns your target and recalls with you.
- [ ] Each recall leads to a purchase or healing.
- [ ] Wards change brush.

| Game time | Bot (team, role, champion) | What happened | What you expected |
|---|---|---|---|

## Tools

Run from the Game folder.

- **Bot log:** the server console prints every decision under `BotTrace` and saves it in `Runtime\Server\Logs`, one file per day, with names like `NunuB_Mid` (B is blue, R is red).
- **Match without a client:** `dotnet Runtime\Server\GameServerConsole.dll --config <file> --port <port> --headless <game seconds>`. `BOT_MATCH_SEED` sets the match seed for comparisons.
- **Finding stuck bots:** `BOT_POSITION_LOG=1` adds `POS` lines five times a second. Fields: time, bot, x, y, walking, speed, health, dead, distance to destination, order, target. Stuck means walking for a second while covering under 30 % of the expected distance.
- **Minion telemetry:** `MINION_STUCK_LOG=1` adds `MINION` lines (START/END of bad target, idle, no progress, not attacking, behind the wave) and, after a headless run, totals per flag.
- **Bot aim telemetry:** `BOT_AIM_LOG=1` adds `AIM`/`AIMRESULT` lines for every aimed bot cast (hit, dodged, intended miss, blocked, out of range, unexplained) and a per-spell summary.
- **Last-hit telemetry:** `BOT_CS_LOG=1` adds a `cs-miss` line with its reason for each minion a laner let die in reach, CS at 5 and 10 minutes, a per-laner table, and the prediction error at the impact of the bots' own attacks. Deliberate misses are `INTENTIONAL`.
- **Regression checks:** see [the test README](../Server/BotRegression/README.md). 628 pass.
- **Deploy to the launcher, with the server closed:** `dotnet build Server\GameServerConsole\GameServerConsole.csproj -c Debug -o Runtime\Server`
- **Roll back:** the binaries from before the bot hints below are in `Runtime\Server-backup-2026-12-24`; older ones in `Runtime\Server-backup-2026-12-23`.
- **Making a champion easier for bots:** override the bot hints in its spell script (`IBotSpellHints` in `GameServerLib\Scripting\CSharp\Scripts\Core\BotSpellHints.cs`): `BotWantsCast`, `BotToggle`, `BotKeepUp`, `BotRange` and `BotAim`. Only the AI reads them. Changes to the ability itself go behind `owner.IsBot`, as in `DravenSpinning.cs`.
- **"Toggle" in the spell data:** `IsToggleSpell` also marks many one-shot and recast spells. Only a script with `BotToggle` is treated as an on/off ability.
