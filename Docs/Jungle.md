# Jungle plan tests (2026-12-17)

Plan under test: start on blue or red buff, a full clear of our side in a fixed direction, then an evaluator that picks
the next action (farm, wait, recall, gank, invade).

Each run is one 10-minute match through run.bat. The human player (Aatrox, BLUE) stays in base. GameInfo.json is
restored after every run. Traces are in a temporary folder (`<run>.trace.txt`).

## Runs

| # | Run | Setup | What it checks |
|---|-----|-------|----------------|
| 1 | Blue start | Blue Nunu (Aggressive), starts Blue; 4 laners on each team | Leash by top + mid; route Blue > Great Wraith > Wolves > Wraiths > Red > Golems; clear time; first decision near bot lane; ganks after the clear; safe invades (no enemy jungler) |
| 2 | Red start | Blue Nunu, starts Red; laners | Leash by the bot duo; route Red > Golems > Wraiths > Wolves > Blue > Great Wraith; ends near top; ganks after the clear |
| 3 | Red team | Red Nunu, starts Blue; laners | The same plan mirrored on the red side (paths out of the red base, red-side camp order) |
| 4 | Solo | Blue Nunu, starts Blue; no laners | No leash; the clear alone; the evaluator with nothing to gank (farm/wait/recall loop); staying hidden; no invades (no ally laner to help) |
| 5 | Two junglers | Nunu on each team, random starts; laners | Invade safety with an enemy jungler; calls for help; jungler vs jungler encounters |
| 6 | Cautious | Blue Nunu (Cautious), starts Red; laners | The playstyle bar: fewer, safer ganks; compare with run 2 |

What to check in every run: no getting stuck, how much the enemy sees the jungler, deaths, recalls and shopping, and
whether each evaluator decision made sense (each one is logged with the options it turned down).

## Results

From run 2 on, each match ends once the clear is done and the first action after it has finished (your request).
Run 1 went on to about 7:20 before I stopped it.

### Run 1: blue start (Nunu BLUE, Aggressive, laners)

**Good**
- The route was exactly as planned: Blue > Great Wraith > Wolves > Wraiths > Red > Golems. The clear was done at
  3:14, at level 4, 96% health and 671 gold, ending in the bot-side jungle. No deaths and no stuck episodes.
- Leash: Garen (top) and Annie (mid) both came, waited in the brush next to blue buff, and hit when it spawned.
- The first decision after the clear was a gank on Sivir (bot lane), the closest lane, as expected.
- Ganks after the clear: 4 attempts, 3 kills (Garen twice, Annie). The mid gank came from the top-river brush; the
  top ganks went straight at Garen.
- Leaving a camp for a gank worked twice (left Wolves for Garen, then left Blue for a Garen at 13% health).
- Invades (no enemy jungler in this run): took the enemy Wraiths and Red, both cleared at full health.
- Recalls to shop: at 1408 gold after a kill, and at 1169 gold. Builds were sensible.
- Seen by the enemy 5% of the time outside base.

**Bad**
- **Leashers stayed too long (bug).** Blue buff died before the jungler's "release" condition fired, so Garen and
  Annie waited in the brush until 2:30 instead of going back to lane at 1:15. The new "don't time out while waiting
  for the spawn" rule kept them there. Fix: release the leash when the first camp is cleared, and only pause the
  timeout before the first spawn.
- **Gank on Sivir ended at once.** Nunu left the brush when Sivir was 1618 units away (the "go after 4 s if within
  1700" rule), but the engage gives up above 1500 ("escaped"). The two numbers contradict each other. Fix: allow
  the starting gap and only call it an escape when the target pulls away.
- The opening wait for Blue (spawns at 1:00) is 13% of the run. That's expected.

### Run 2: red start (Nunu BLUE, Aggressive, laners)

**Good**
- Route exactly as planned: Red > Golems > Wraiths > Wolves > Blue > Great Wraith. The clear was done at 3:33, at
  level 4 with 79% health, ending next to top lane.
- Leash: Sivir and Lux (the bot pair) waited in the brush by red buff, hit it at 1:01, and were released at 1:13 to go
  back to lane. Correct here.
- First decision after the clear: a safe invade on the enemy Red (top side, near where the clear ended). It was
  cleared at full health. The next decision was to farm our respawned Wraiths.
- Seen by the enemy 3% of the time.

**Bad**
- **Walked under the enemy mid turret (bug).** From the enemy Red back to our Wraiths, the river crossing was picked
  on the wrong side, so the straight walk went past the enemy mid turret and Annie: 67% health lost in 6 s. The
  evaluator then correctly sent it home (recall 3.00). Fix: routes now avoid enemy turret range and pick the river
  crossing that is shorter and safe.
- The trace flagged "STUCK" while it was only waiting for Red to spawn (wording "clear: wait…"); trace-only bug.

## Changes after runs 1–2 (before runs 3–6, and reruns of 1–2)

- **Your request:** small camps (Wolves, Wraiths, Golems, Great Wraith) now first spawn at 0:45 instead of 1:30.
  Buffs stay at 1:00 (they were never at 0:30; 0:30 is the first lane minions). Changed in
  `Server/Content/GameClient/LEVELS/Map1/Scripts/NeutralMinionSpawn.lua` (GroupDelaySpawnTime -10 → -55).
- Leash: released when the first camp is cleared at the latest; the "don't time out" pause only applies before the
  first spawn.
- Gank: leaving the brush from up to 1700 away no longer counts as "escaped" at once.
- Paths: detours around enemy turrets; the river crossing side is chosen by total length plus turret danger.
- Trace: waiting is no longer reported as stuck.

### Rerun 1: blue start, small camps at 0:45 (mid still leashing)

- Leash: Garen and Annie hit at 1:00 and were released at 1:05, when blue buff reached half health. They went back
  to lane on time (the leash bug is fixed). Nunu then finished blue alone by 1:26 at 74% health.
- The clear was the same order and done at 3:19, level 4, full health. Spawning small camps at 0:45 doesn't speed up
  a blue start, because the clear can't begin before blue at 1:00. From then on, no camp on the route had to be
  waited for.
- First decision: invade the enemy Blue buff, through the bot-river crossing (the new route planner). It worked, but
  a level-4/5 Nunu took 40 s and ended at 42% health, so the next decision was to recall. **Note:** invading an
  enemy *buff* right after the clear is expensive. Maybe require level 5+ for enemy buffs, or score them lower.
- Seen 2% of the time.

## Change after rerun 1 (your request)

- **Mid no longer leashes.** The buff next to top lane is leashed by top only, the buff next to bot lane by the bot
  pair only. This is mirrored for the red team, because the lane is picked by which one is next to the buff.
  Runs r1–r6 below use this build.

### r1: blue start, no mid leash (old timers: buffs 1:00, small 0:45)

- Leash: only Garen came. He waited in the brush and hit at 1:00, and was released at 1:07. Blue was cleared at 1:21
  with 63% health (one leasher means more damage taken than with two).
- Clear in the planned order, done at 3:11, level 4, full health, in the bot-side jungle.
- After the clear it farmed the respawned Wraiths, then went to invade the enemy Red through the top-river crossing.
  On the way, Annie (mid) showed up: the invade was cancelled with a call for help, and the evaluator switched straight
  to a gank on Annie (1.45), which went from the top-river brush into an engage.
- The match ended there because of the "first action finished" rule (the invade ending counts), so the gank's
  outcome isn't in this run.
- Seen 1% of the time. No deaths, nothing stuck.

## Camp timer change (your request, from run r2 on)

- Red and blue buffs now first spawn at **0:45**, and every other camp at **1:00** (GroupDelaySpawnTime: buffs -55,
  small camps -40, on a 100 s base). Run r1 still had buffs at 1:00 and small camps at 0:45. The blue start is rerun
  at the end (r1b) on the new timers.

### r2: red start (new timers: buffs 0:45, small 1:00)

- Leash: Sivir and Lux waited in the brush, hit red at 0:46, and were released at 0:50. Red was cleared at 1:06.
- Clear in the planned order (Red > Golems > Wraiths > Wolves > Blue > Great Wraith), done at 3:19, level 4, ending
  next to top lane. Health stayed around 50–64% the whole clear (no stop to heal), finishing at 61%.
- First decision: gank Garen at top (he was at 28% health). It ended 0.6 s later, "reached its turret": Garen was
  already walking home low, so he got to his turret at once. **Note:** a low-health laner who is already retreating
  scores high but is a bad target. The gank score should account for which way the target is moving.
- The next decisions were sensible: farm the respawned Wolves, then Wraiths. Never seen by the enemy (0%).

### r3: red-team jungler, blue start (new timers)

- Mirrored correctly: red's Blue buff (next to bot lane) was leashed by the red bot pair (Sivir and Lux). They waited
  in the brush, hit at 0:45, and were released at 0:49.
- Clear in the planned order on the red side (Blue > Great Wraith > Wolves > Wraiths > Red > Golems), done at 2:55,
  level 4, full health, ending in red's top-side jungle.
- First decision: gank Annie at mid from 3962 away with no brush to hide in. The new direct approach walked over,
  but Annie reached her turret first (10 s). Then it decided to invade our Blue buff through the top-river crossing.
  The match stopped there.
- Seen 2% of the time. No deaths, nothing stuck.

Testing stopped at your request after r3. Runs r4 (solo), r5 (two junglers), r6 (Cautious) and r1b were not run on
the final build.

## Summary

**Working as planned**
- Start on red or blue; the leash comes from the lane next to the buff only (top, or the bot pair; mirrored on red).
  Leashers wait in the brush, hit when it spawns, and go back to lane once it's half dead.
- The clear takes all 6 camps of our side in the fixed order, in about 3:00–3:20, at level 4. No ganks or invades
  during it, no deaths, no stuck episodes in any run.
- After the clear the evaluator makes sensible choices: farm respawned camps, gank, invade when safe, recall when hurt
  or rich. Every decision is logged with its alternatives.
- Invades cancel and call for help when an enemy shows up; the jungler then switches to fighting or ganking.
- Ganks attack only the champion. Kills in the longer runs came from brushes and from direct approaches.
- Routes go around enemy turrets and cross the river on the safe side. The enemy saw the jungler 0–5% of the time.

**Open items to consider**
1. Gank target choice: don't pick a laner who is already retreating to its turret (r2), and be careful with long
   direct walks from 4000 away (r3). Both ended with "reached its turret".
2. Enemy-buff invades right after the clear are costly (rerun 1: 42% health left). Maybe require level 5+ or score
   enemy buffs lower.
3. With one leasher (top side), blue is cleared at lower health (63%).
4. Not tested on the final build: a solo jungler, two junglers (invade safety against an enemy jungler), and Cautious.
5. Known content error in every run: missing particle `sivir_passivehaste.troy` (Sivir's passive visual).
