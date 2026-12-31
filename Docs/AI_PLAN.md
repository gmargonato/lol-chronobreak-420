# Bot AI: what we set out to do, what we built, and what came of it

*Written 2026-12-31. It replaces the earlier checklist plan. It describes the code on the local `sandbox` branch at commit `287530cd`. That work is not on `main`.*

This is the record of one round of work on the bots, written for whoever continues it. It explains the goal, the design, what each part does today, how it was measured, what did not work, and where to go next. You can read it from start to end, or go straight to the part you need:

1. [The short version](#1-the-short-version)
2. [What we set out to do](#2-what-we-set-out-to-do)
3. [What we built](#3-what-we-built)
4. [How we tested](#4-how-we-tested)
5. [Full match results](#5-full-match-results)
6. [Checkpoints and scenarios](#6-checkpoints-and-scenarios)
7. [The open problems](#7-the-open-problems)
8. [What we never started](#8-what-we-never-started)
9. [What we learned](#9-what-we-learned)
10. [How to continue](#10-how-to-continue)
11. [Sources](#11-sources)

---

## 1. The short version

One person plays one role and the other nine players are bots. We wanted that to feel like a real match: teammates who play with you, opponents with a plan, and people who sometimes get it wrong.

The bots now judge fights with a real calculation instead of health percentages, share one plan per team, dive with rules, trade objectives across the map, and group up to finish a game they are winning. In the last ten full test matches, seven ended with a destroyed Nexus within 25 minutes, with no crashes and few bad dives.

Three things are still clearly wrong. Side lanes are often left without anyone after the first turrets fall. Bots die slightly more than we wanted. Bot ADCs farm too little. Finishing a game works about half the time in the test built for it.

Two cautions matter before you build on this:

- **We have not shown that the new bots are better than `main` in every way.** In a small early sample, bots on `main` died about as often and their ADCs farmed more. Section 5 has the numbers.
- **No person has judged the result yet.** All results here come from matches without the game client. They say nothing about how the bots look or feel to play with.

The parts that depend on a person, such as answering pings, human-like mistakes and mood, were postponed on purpose and do not exist yet.

---

## 2. What we set out to do

### The starting point

Some things already worked and were to be kept: aiming, last-hitting, safe recalls, choosing jungle camps, fair memory of what was seen in the fog, trinket warding, roaming, and gathering for Dragon and Baron.

Reading the code showed fourteen gaps. These were the ones that shaped the work:

- **Fights were judged by health percentage and headcount.** Items, levels, damage and most cooldowns were ignored. Enemy spell damage was even calculated with the bot's own stats.
- **Low health always meant going home,** even with a certain kill in front of the bot.
- **Nothing changed when the lanes ended.** Laners followed their starting lane all game. Nobody split-pushed on purpose, and nobody decided what to take after a won fight.
- **Trading objectives across the map never ran.** The code sent bots to a turret and another check then refused to let them near it.
- **Teleport was used too easily,** and Flash only as a last-second escape.
- **Crowd control was recognised for only a few champions.**
- **The old tests proved little.** They ran without the match's gold and experience bonuses, mostly on one seed, and there was no "before" measurement.
- **Bots ignored pings, and personality only mattered in lane.**

### Decisions made by the user

These still apply. Do not reopen them without asking.

- Bots have a mix of skill levels, and reliable teammates matter more than clever enemies.
- Teammates may make human mistakes, but never in the last defence of the base.
- The human's pings are considered, and clearly bad ones are refused. Bots communicate with pings only.
- Bots may tilt a little, and get over it within about 90 seconds.
- Bot personalities are not shown. The player discovers them.
- When the human is ahead, bots play around them as they would around any strong ally.
- Bots do not surrender.
- The reference settings are +200% gold and +130% experience, so power spikes come early.
- Everything that needs a human's judgement comes last.

### Rules for the bots

- Decisions read the state of the game, not the clock. Only the public Dragon and Baron timers may be used.
- Bots never use hidden information: no positions in fog, no cooldowns they did not see, no secret monster timers.
- The engine never names a champion. Champion knowledge lives beside that champion's scripts, and a missing or broken hint must never crash a bot.
- Bots place the free trinket and never buy wards. Supports follow their three build types.
- Lee Sin, last-hitting, safe recalls and jungle clears must not get worse.

Left out on purpose: an engine rewrite, machine learning, planners such as GOAP, a separate brain for each champion, mechanics added after patch 4.20, lane swaps, level 1 invades, fake recalls, revenge targeting, and bots that learn the player's habits.

---

## 3. What we built

The bot code is in `Server/GameServerLib/Scripting/CSharp/Scripts/Core/`. File names below are in that folder.

### One estimate behind every fight

`GenericBot.FightEstimate.cs` plays out a fight in small steps for up to eight seconds, with the real stats of everybody involved. Our cooldowns are exact. Theirs come only from casts the bot saw. It answers with a **margin** from -1 (we die first) to +1 (they die first), a **confidence** that drops when enemies are missing, and how long each side lasts.

A bot may start a fight from about +0.15 and leaves at about -0.10. The gap stops it from hesitating. If the enemy dies at least half a second before the bot does, the bot finishes the kill even at very low health.

Lane trades, ganks, dives, objectives and Teleports all use this estimate. Of 572 fights the bots judged winning, 24 (8%) were lost without a kill; our limit was 30%. This is the most reliable piece of the work. Look for the fault elsewhere first.

### Dives

A bot dives only if the target dies before the turret kills the bot, the turret has something else to shoot, the target has no known way out, nobody missing can arrive in time, and there is a way back. With two bots the tankier one goes first. All seven dive checkpoints pass, and bad dives in full matches are within the target.

### One plan per team

`GenericBot.Strategy.cs` holds `TeamPlan`. Once a second it looks at the map and may give each bot an order: hold a lane, split, cover a wave, group, take a building, defend or reset. People never receive orders; the plan fills in around them. It checks these questions in this order:

1. **Is a Nexus in danger or open?** Defend, or race if theirs falls first.
2. **Did we just win a fight?** Take the best building or monster the enemies' death time allows, or go home if everybody is hurt.
3. **Are we two or more short?** Everybody waits behind a turret.
4. **Is an objective about a minute away while we carry a lot of gold?** Shop together first.
5. **Can we take Dragon or Baron?** If not, hit something on the other side of the map.
6. **Are we far ahead?** Up to four bots break one lane together while one looks after the other waves.
7. **Otherwise,** give every wave an owner.

The sixth and seventh questions apply in the **map phase**, which begins when two lanes have lost an outer turret or an inner turret falls. The phase is defined in `MapPhase`, in `BotDecisions.cs`. Before that, a jungler with nothing to do covers lanes whose owner is away.

"Far ahead" compares the levels and items of both whole teams, dead players included, and starts at 20% more. Counting only living players made one kill look like a huge lead. The exception is an enemy base that is already open: then only living enemies count, because the dead cannot defend it.

### Finishing the game

Winning teams used to reach the last two turrets and walk home for a wave. Now three or more healthy bots who outnumber every living defender attack those turrets without a wave (`Storming` in `GenericBot.cs`). Bots under half health step out. A group already deep in the enemy base waits near the turret instead of walking home.

### Staying alive

- **Running the right way.** A bot far from its own lane used to flee *towards that lane*, often through the enemies. It now runs home.
- **Heal and Barrier in time.** They are used when the damage of the last second says the bot will be dead within the next. ADC deaths with Heal unused went from 25 of 33 to 0 of 29.
- **Holding a turret from behind.** When outnumbered, bots stand well behind the turret and attack only somebody under it.
- **Leaving a deep side lane** when alone with nobody visible.

### Smaller changes

- **Teleport** joins a fight only if somebody there has just lost a fifth of their health and the estimate says our arrival changes the result. Any carrier may use it, not only the top laner.
- **Flash** can now finish a kill, start a fight, dodge or escape.
- **Reactions** take 0.15 to 0.26 seconds depending on skill, measured from the moment the spell appears. No bot is faster than 0.15.
- **Recalling bots** keep the hiding spot they chose. The average recall fell from 12.0 to 10.7 seconds.
- **Dragon and Baron:** bots stop waiting at a pit when too few teammates come.
- **Spells in lane:** with an enemy near, at most one damage spell goes into the wave.
- **Crowd control tags** now cover all 400 abilities the lab checks; before, 14 did. Damage hints exist for the ten champions of the test lineup.
- **Boots** adapt to the enemy team (`GenericBot.Build.cs`). A logic test covers it, but it was never confirmed in a live match.
- **A decision log** writes one line for each fight, death, dive, objective, Teleport and Flash, with the reason (`BotDecisions.cs`). It does not record what was traded for an objective.

---

## 4. How we tested

Everything runs in `Server/ChampionLab`, a program that plays the real server without the game client. There are three kinds of test.

A **checkpoint** sets up one situation, such as "Dragon spawns in 40 seconds", and each of its **branches** changes one thing. It lasts 15 to 90 game seconds and passes if at least 80% of the seeds behave as wanted. A **scenario** is an older single test, numbered S01 to S42. A **full match** plays ten bots until a Nexus falls or 25 minutes pass.

The base lineup is Malphite, Rammus, Annie, Caitlyn and Janna against Maokai, Master Yi, Lux, Miss Fortune and Leona. The lab reads gold, experience and pacing from the user's match settings and calls this `match` conditions; `neutral` has no bonuses. Most results here are for `match` only.

| To do this | Use |
| --- | --- |
| Run a checkpoint branch on many seeds | `--checkpoint CP5 --branch c --seeds 1-10 --conditions match --parallel 4` |
| Run a scenario | `--scenario S05 --seed 1 --conditions match` |
| Play a match | `--match 1 --minutes 25 --lineup base --conditions match` |
| Play the same match with the teams swapped | `--lineup swap` |
| Time a jungle clear | `--clear MasterYi --seed 1` |
| Run the logic tests, or check the ability tags | `--ai-tests`, `--tags` |
| Check that one champion's abilities do not crash | `--smoke Annie` |

Three environment variables help to find a cause. `LAB_DIAG=1` prints where everybody was and what they were doing each second. `LAB_TRACE=1` prints each bot's own reasoning. `BOT_CS_LOG=1` explains every missed minion. `README.md` in the lab's folder describes how to build it.

---

## 5. Full match results

The last ten matches (seeds 1 to 10, base lineup, `match` conditions) are the best summary of where the bots stand. "Before" is the same day's version without the finishing rules.

| Measure | Before | Now | Target | Reached |
| --- | --- | --- | --- | --- |
| Matches ended within 25 minutes | 3 of 10 | 7 of 10 | 7 of 10 | yes |
| Bad dives per team per match | 0.30 | 0.20 | 0.3 or fewer | yes |
| Won fights that led to an objective | 12 of 29 | 14 of 27 | 50% | yes |
| Teleports that helped | 32 of 64 | 25 of 52 | 45% | yes |
| Stuck bots, all ten matches | 3 | 2 | 3 or fewer | yes |
| Crashes | 0 | 0 | 0 | yes |
| Deaths per match | 26.3 | 23.1 | 22 or fewer | no |
| Turrets attacked with no defender | 61 of 211 (29%) | 55 of 164 (34%) | 20% or fewer | no |
| ADC minions at 10 minutes | 59 | 59 | 68 | no |

Treat these as a range. Six further matches with the teams swapped were weaker: three of six ended in time, with 22.0 deaths, 0.42 bad dives per team and six of 15 won fights used.

Red won all ten matches that finished across those two sets, even after the swap. We checked whether one side of the map has an advantage and found none. In twelve swapped ten-minute matches the average lead was slightly Blue's, and both sides finish about equally often in the finishing checkpoint. We consider it chance.

### Compared with `main`

At the start we played five matches with the bots from `main`:

| Measure | `main` | `main`, gold bug fixed | Bots now |
| --- | --- | --- | --- |
| Matches played | 5 | 5 | 10 |
| Ended within 25 minutes | 3 | 3 | 7 |
| Deaths per match | 23.2 | 19.0 | 23.1 |
| ADC minions at 10 minutes | 73 | 70 | 59 |
| Turrets attacked with no defender | 28% | 27% | 34% |
| Won fights that led to an objective | 4 of 10 | 3 of 9 | 14 of 27 |
| Stuck bots per match | 0.8 | 0.4 | 0.2 |

The gold bug is that `main` pays about a thousand times too much passive gold from one item statistic (`IncFlatGoldPer10Mod`). It is fixed on `sandbox`, in `Functions.Stats.cs`.

The samples are small, the seeds differ, and the lab itself was corrected in between, so this is not proof in either direction. It does suggest that the new bots fight more and use won fights better, but farm less. **The drop in ADC farm deserves an honest look:** we never found out whether it comes from extra fighting or from something we broke. Playing `main` and `sandbox` again on the same ten seeds with today's lab would answer it.

---

## 6. Checkpoints and scenarios

In the last complete run, 61 of 76 checkpoint branches passed (10 seeds each) and 34 of 39 scenarios passed (3 seeds each). One branch, CP6.h, was added afterwards. All 17 logic tests pass. A six-camp jungle clear takes Master Yi 146 to 153 seconds and Lee Sin 153 to 156, about the same as on `main`.

### What passes

- **Lane (CP1):** short trades at even strength, refusing a stronger opponent, punishing a missed spell, and stopping a chase into the fog.
- **Ganks (CP2):** all six situations, including leaving when seen and not ganking a losing fight. CP2.a is right at the pass mark.
- **Dives (CP3):** all seven.
- **Dragon (CP4):** all except contesting the enemy's fifth Dragon. Trading across the map went from 4 of 10 to 10 of 10.
- **After the lanes (CP5):** the split-pusher backs off when enemies are missing, and pushes less without an escape. When the human top laner groups mid, a bot takes the top wave (16 of 20).
- **Closing (CP6):** using a won fight, resetting when hurt, Baron, defending when outnumbered, and breaking a lane when far ahead.
- **Unusual situations:** most of the role checkpoints (T, J, M, A, U and X), such as stolen buffs, no Smite, a missing opponent, clones, invisible or reviving enemies, two lanes under attack, and both teams racing for the Nexus.

### What fails

Where a branch ran more than once on the current bots, the runs are added together.

| Check | Situation | Passes |
| --- | --- | --- |
| CP1.b | We have 25% health, they have 10%: finish the kill | 5 of 10 |
| CP1.f | No escape: turn and use everything | 5 of 10 |
| CP4.f | The enemy is about to take a fifth Dragon | 5 of 10, and 14 of 20 on an earlier version |
| CP5.a | Every wave gets one owner within 20 seconds | 7 of 20 |
| CP5.b | A strong duelist splits while the other four avoid a fight | 9 of 26 |
| CP5.c | Two enemies answer the splitter: the others take something | 7 of 26 |
| CP5.f | The human splits: bots stay away and hold elsewhere | 9 of 20 |
| CP6.g, CP6.h | Their base is open and one is dead: go in together | 26 of 50 and 16 of 30 |
| X1.a | Two top laners and no jungler | 3 of 10 |
| T2.a | Two enemies in our lane: survive | 22 of 30, just under the mark |
| M1.a | The mid opponent roams: follow or punish | 10 of 20 |
| M3.a | No mana and a big wave at our turret | 2 of 10 |
| A1.a | The support never returns: farm safely | 4 of 10 |

| Scenario | Situation | Passes |
| --- | --- | --- |
| S05 | Kill a target that uses Flash | 5 of 10 |
| S12 | Twisted Fate picks the right card | 2 of 3 |
| S14 | Lee Sin follows his first Q with enough damage | 0 of 3 |
| S31 | Teleport turns a fight around | 1 of 3 |
| S34 | Reach level 2 first in the bottom lane and use it | 1 of 3 |

S05 fell from 8 of 10 for a good reason: its target, Lux, now uses Heal in time. Consider changing the scene.

Some results rest on thin evidence. Neutral conditions were not rerun for everything. No scenario proves each use of Flash. The corrected enemy spell damage was confirmed only through the fights that use it.

---

## 7. The open problems

For each problem: what happens, what we know about the cause, and what was tried. The last lines are suggestions, not tested ideas.

### Side lanes without an owner (CP5.a, CP5.f, X1.a)

This is the weakest area and the player is likely to notice it. After fights and recalls, waves reach our turrets with nobody there. In traced matches the nearest free bot was usually 5,000 to 7,000 units away, covering another lane or walking to an objective. In CP5.a, both side laners lose their trade within 20 seconds and go home. So there is no single faulty rule; several reasonable decisions add up to an empty lane.

Idle junglers now cover abandoned lanes, and a bot sent to a lane keeps going. That took CP5.a from 3 to 10 of 20 at the time, but the gain has not held. Three ideas made things worse and were removed: backing off from every losing trade, giving a lane away while its owner is home, and letting a shopping bot keep its lane.

*Suggestion:* work on why laners lose the trade and leave, rather than on who replaces them.

### Split-pushing (CP5.b, CP5.c)

The duelist leaves the side lane too easily, and when two enemies answer the splitter, the other four gain nothing. One cause is clear from a trace: after a won fight all five choose one distant turret and arrive as the enemies come back.

Limiting that walk to two thirds of the enemies' death time looked right, but CP5.c went from 5 of 10 to 1 of 10, so it was removed. Keeping the pressure on for longer did not help either.

*Suggestion:* split the group after a won fight, so that bots already near a turret stay with it. This was not tried.

### Finishing the game (CP6.g, CP6.h)

The new rules moved this from 1 of 10 to about half. In failed runs the team is ahead and loses nobody, yet the last turrets take little or no damage.

*Suggestion:* trace a failed seed and see which condition of `Storming` is not met; being fewer than three nearby is the first thing to check.

### ADC farm and laning alone (A1.a)

ADCs have about 59 minions at 10 minutes. Last-hitting is fine: in traced matches they took 63 of the 76 minions that died within reach. The rest is time away from the lane, through deaths and trips to base. Alone against a stronger opponent, the ADC is often pushed off the wave.

*Suggestion:* first compare with `main` as described in section 5. If `main` still farms more, find the change responsible.

### The mid laner when the opponent leaves (M1.a)

When Lux walks to the bottom lane in plain sight, Annie mostly waits in lane at full health. She neither follows nor pushes hard enough. Letting bots use abilities on any group of minions in reach did not help (6 of 10 without it, 4 of 10 with it).

### No mana with a big wave at the turret (M3.a)

Annie falls from 80% to about 20% health within 15 seconds. The cause is the wave, not the enemy champion, who lands one hit. She walks up before the minions have anything else to attack.

Waiting 700 units behind the turret until the wave attacks it failed (0 of 10). She stood where she was told, yet fell from 80% to about 40% health in ten seconds and never got a last hit. We did not measure what was hitting her there. *Suggestion:* measure that first; if it is still the wave, 700 units is not far enough.

### Last stands (CP1.b, CP1.f)

The finishing Flash used to be refused at low health; that is fixed and helped a little. In CP1.f, Annie dies in about a second, and Master Yi's Alpha Strike avoids her biggest spell. Part of this may simply be a hard scene.

### The fifth Dragon (CP4.f)

Bots go, but arrive one at a time. Making them wait for each other let the enemy finish the Dragon and dropped the result from 14 of 20 to 5 and 7 of 20, so it was removed.

### Deaths

ADCs and supports die most. The fixes in "Staying alive" took ADC deaths from 8.1 to 6.5 per match. The total is still about one above the target.

### Teleport (S31)

It now helps about half the time in matches, which meets the target. S31 still fails because the bot calculates that it would lose even after arriving. It may be right, in which case the scene needs work.

### Small ones

- **S12:** Twisted Fate does not pick the red card. Not investigated.
- **S34:** the bottom lane reaches level 2 first but starts no trade. Not investigated.
- **S14:** Lee Sin now casts the second Q, but his total damage stays short. Four attempts were made.

---

## 8. What we never started

The user decided that these need a person's feedback, so they come after the first playtest. The designs below are proposals.

### Bots that feel human

Six personalities exist (Farmer, Bully, Opportunist, Playmaker, Conservative and Gambler), but they affect only the lane. Aiming and last-hitting mistakes also exist. The idea is to vary choices that are nearly equal and never to add a stupid one:

- **Identity:** a Gambler accepts worse fights than a Conservative, also for dives, chases and objectives.
- **Choice:** among options within about 10% of the best, pick one by weight and stay with it.
- **Attention:** weaker or busy bots look at the map less often and notice things late.
- **Misjudgement:** each fight has one fixed error in how the enemy's damage is judged, up to 5, 12 or 20% by skill.
- **Mood:** kills, deaths and lost objectives shift aggression a little, for about 90 seconds.

None of this may apply to the last defence of the base, to Smite, or to a certain kill. Setting `BOT_CHAOS=0` already switches off the randomness that exists, for logic tests.

A mirror match with the same champions on both teams (planned as X5) should then give a different story on each of ten seeds.

### Playing with a person

Bots ignore pings today: the server only passes them on to players. The plan was that a danger ping makes bots careful, an assist ping makes them consider joining, and an objective ping counts as a vote. Bots should follow a good engage within about a second, refuse a terrible one with a ping, and not target someone just for being human.

The tests for this put a simple scripted player in the human's seat. It would stand still in base, overextend, start a good fight, start a terrible fight, play jungle, roam as support, or play normally.

---

## 9. What we learned

**Ten matches cannot compare two versions.** The same code, played twice on the same ten seeds, ended two matches the first time and seven the second. Deaths went from 32.8 to 23.2. We drew wrong conclusions from such samples and had to withdraw them. Use full matches for crashes, stuck bots and very large changes. Judge single edits with checkpoints on 10 to 20 seeds, old version against new.

**A seed does not repeat a match.** Some rolls ignore it. Count how often something happens and do not expect one run to come out the same.

**Look for a fault in the test as well as in the bot.** Many failures were the lab's. Scenes shared champions with earlier scenes, paused bots kept walking, shown enemies vanished after one frame, and the map script made turrets invulnerable ten seconds in. Teleports were noticed only on landing, so every Teleport figure from before 31 December is too low. When a test is wrong, correct the scene, write down why, and leave the pass condition alone.

**Never make a test easier so that it passes.** This happened once, with weaker opponents for Lee Sin. It was noticed and put back.

**Trace first, then edit.** The changes that worked came from watching one bad run second by second: fleeing through the enemies, unused Heal, walking home from the enemy base. The changes that failed were usually logical rules added without knowing the cause.

**Sensible rules can still do harm.** Waiting for teammates, backing off when losing, and shorter walks all sound right, and all made results worse. Remove such a change even if you like it.

**Do not start more than four runs at once.** The computer crashed with eight. No link was proven, but the limit costs little.

**Keep batches short.** The user objected to runs lasting many hours. Say how many runs you plan and how long they should take, and stay under an hour.

---

## 10. How to continue

`AGENTS.md` in the project root has the rules for branches, builds and commits. They come before anything here. In short: change code only in `Game-Sandbox`, build with its `tools/deploy.ps1`, keep documents in `Game-Main/Docs`, and do not merge or push unless the user asks.

A sensible order:

1. **Listen to the user's playtest.** The build is ready and their notes outrank every list here. Ask for the champion and the game time, then find that moment in the server log.
2. **Settle the comparison with `main`** on the same seeds and the same lab, especially ADC farm.
3. **Fix what the player notices most.** We expect that to be side lanes and finishing.
4. **Build the human side** described in section 8.
5. **Leave the small scenarios for last,** unless the user runs into them.

For each problem, work like this. Trace a failing run and name the cause: an engine rule, a missing champion hint, a tuning value or a bad scene. Change one general rule. Run the affected checks on the old and the new version with the same seeds, and also the neighbouring checks it could break. Keep the change only if it helps. After five different attempts, write down what you learned and move on.

The user decides when the work is finished. Agree on that at the start: "every check passes" may never happen, while "each problem is fixed or explained" can.

When you finish something, update the section of this document it belongs to, in plain sentences and with the number of runs. Correct old statements in place instead of adding a log at the end. For champion work, also update `CHAMPIONS.md`.

The sandbox commits, oldest first, show how the code got here:

| Commit | What it brought |
| --- | --- |
| `e9f2f37b` | Fight estimate, map phases, team plan, checkpoints |
| `bbe574f0` | Human reaction times, kills on targets that flash |
| `6247e9f0` | Idle junglers cover lanes |
| `7a55eb16` | Recall spot, no endless waiting at Dragon and Baron |
| `160814da` | Trades across the map, finishing Flash |
| `a2d5ab78` | Spells kept for the fight, steadier lane choice |
| `357edaa8` | Role situations and their 20 scenarios |
| `f8b2e0af` | Breaking a lane when far ahead |
| `f24817af` | Fleeing home, Heal in time, holding turrets, Teleport |
| `262b05cb` | Finishing the game |
| `287530cd` | Finishing checkpoint for the other side |

---

## 11. Sources

The design drew on these. Those marked *read* were opened; the others were seen only as search summaries, so use them for principles and not for numbers. No match videos were watched, and modern guides may not fit patch 4.20. Code comments such as `[S16]` can mean a source here or a scenario of the same number, so check the context.

**AI design:** S1 [Riot: Leveling Up Bots](https://www.leagueoflegends.com/en-us/news/dev/dev-leveling-up-bots/) (read) · S2 [Riot: New Bot AI](https://www.leagueoflegends.com/en-us/news/dev/dev-new-bot-ai-oh-my-coming-14-6/) (read) · S3 [Utility theory](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter09_An_Introduction_to_Utility_Theory.pdf) · S5 [Influence maps](https://www.gameaipro.com/GameAIPro2/GameAIPro2_Chapter30_Modular_Tactical_Influence_Maps.pdf) · S10 [Utility considerations](https://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter13_Choosing_Effective_Utility-Based_Considerations.pdf) · S23 [Intelligent mistakes](https://www.gamedeveloper.com/programming/intelligent-mistakes-how-to-incorporate-stupidity-into-your-ai-code) (read) · S24 [OpenAI Five](https://openai.com/index/openai-five-benchmark/) · S35 [BotPrize](https://en.wikipedia.org/wiki/Computer_game_bot_Turing_test)

**Lane:** S11 [Trading](https://dignitas.gg/articles/Beginners-Guide-to-Trading) · S12 [Waves](https://mobalytics.gg/lol/guides/wave-management) · S13 [Recalls](https://dignitas.gg/articles/going-home-how-to-time-recalls-to-create-an-advantage) · S15 [Roaming](https://mobalytics.gg/lol/guides/everything-you-need-to-know-about-roaming-in-lol) · S32 [Baiting](https://www.redbull.com/int-en/league-of-legends-terms-dictionary), [lane mistakes](https://www.engadget.com/2013/02/21/the-summoners-guidebook-punishing-common-lol-laning-mistakes/) · S33 [Cheese](https://dignitas.gg/articles/cheese-to-win-a-guide-to-cheesing-in-league-of-legends), [invades](https://mobalytics.gg/lol/guides/5-tips-to-prevent-invades)

**Fights and dives:** S18 [Teamfights](https://mobalytics.gg/lol/guides/everything-you-need-to-know-about-team-comps-and-teamfighting) · S19 [Tower dives](https://dignitas.gg/articles/how-to-successfully-tower-dive-in-lol) (read) · S20 [Setting up a dive](https://dignitas.gg/articles/a-helpful-guide-on-how-to-set-up-a-dive-in-league-of-legends) (read) · S21 [Turret aggro, modern numbers](https://blog.loltheory.gg/tower-dive-lol/) (read) · S36 [When to retreat](https://dignitas.gg/articles/flight-over-fight-a-guide-to-disengaging-and-retreating-in-league-of-legends) (read)

**Map play:** S14 [Patch 4.20](https://wiki.leagueoflegends.com/en-us/V4.20) (Dragon stacks one to four are permanent, the fifth lasts 180 seconds) · S16 [Teleport](https://dignitas.gg/articles/blogs/League-of-Legends/7487/teaching-the-teleport-a-guide-to-teleporting), [split push](https://mobalytics.gg/lol/guides/how-to-split-push) · S17 [Warding](https://www.redbull.com/us-en/league-of-legends-how-to-ward) · S22 [Mid to late game](https://dignitas.gg/articles/macro-game-level-up-a-mid-to-late-game-league-of-legends-guide) (read) · S27 [Baron](https://dignitas.gg/articles/guide-to-low-elo-baron) · S28 [1-3-1](https://mobalytics.gg/blog/lol-how-to-play-1-3-1/) · S37 [After the turrets fall](https://dignitas.gg/articles/midgame-mindset-what-to-do-after-the-turrets-fall) (read) · S38 [Closing games](https://dignitas.gg/articles/closing-games-ways-to-successfully-end-the-game)

**Real matches:** S25 [Team spacing by skill, Dota 2](https://arxiv.org/pdf/1603.07738.pdf) · S26 [Five Dragons, 951 games, 2015](https://archive.runeterra.net/na/esports/ssTFvhwF) (read) · S29 [2015 professional play](https://www.rotowire.com/esports/article/lol-season-splits-changing-meta-sign-of-things-to-come-27545) · S30 [Common low-level mistakes, 2015](https://dignitas.gg/articles/sins-of-silver-mistakes-low-elo-players-insist-on-making) (read) · S31 [Tilt in esports players](https://www.diva-portal.org/smash/get/diva2:1773801/FULLTEXT01.pdf) · S34 [Gold lead at 15 minutes](https://dotesports.com/?p=28694)
