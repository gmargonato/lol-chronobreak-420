# Bot Champion Hints & Guides Plan

Started 2026-12-31. Goal: make `GenericBot` play every enabled champion well through **per-spell hints (`IBotSpellHints`)** and **per-champion guides (`IBotChampionGuide`)** living next to each champion's scripts—without adding champion-specific logic or a giant lookup table to the engine.

- **Scope:** the 100 enabled (`[DONE]`) champions in [CHAMPIONS.md](CHAMPIONS.md). The 22 `[DISABLED]` champions are out of scope until re-enabled.
- **Where code goes:** `Game-Sandbox` only (`Server/GameServerLib/Scripting/CSharp/Scripts/Core/` for Phase 1; `Server/Content/Chronobreak-Scripts/Characters/<CodeName>/` for Phases 2–4). This plan stays in `Game-Main/Docs/`.
- **Architecture rule (from [AI_PLAN.md](AI_PLAN.md)):** Champion knowledge lives beside the champion's scripts, and a missing or throwing hint must never crash a bot.

`[x]` = implemented on `sandbox`. `[ ]` = still to do.

---

## Baseline Audit (Updated 2026-12-31, `Game-Sandbox`)

| Layer | Coverage (Enabled) | Notes |
| --- | ---: | --- |
| `BotIntent` tags on spells | 100 / 100 | Complete across all enabled champions |
| Behavioral spell hints (`BotWantsCast`, `BotShot`, `BotToggle`, `BotAim`, `BotRange`, `BotKeepUp`, `BotHelpsAllies`, `BotWantsRecast`) | 100 / 100 | Complete across all enabled champions |
| `BotDamage` (custom burst estimate for `FightEstimate`) | 33 / 100 | 14 baseline + 19 priority execute/true-damage/%HP/burst champions |
| `ChampionKit` / `IBotChampionGuide` | 100 / 100 | All 100 in script-side `CharScript` via `IBotChampionGuide`; `ChampionKit.cs` is champion-agnostic |

---

## Phase 1: Engine Cleanup (Unblock Safe Rollout)

Before giving `IBotChampionGuide` to more champions, remove slot-number assumptions in `ChampionKit.cs` so assigning `Fighter`, `Assassin`, or `Tank` never misgates a champion's spells (for example, holding a steroid ultimate until 35% HP, or failing to gate a `Q`/`W` dash).

- [x] Add `IBotChampionGuide` interface (`BotSpellHints.cs`) and crash-safe `SafeChampionKit` loader (`GenericBot.Baseline.cs`).
- [x] Add `BotIntent` flags and `SafeIntent` / `InferIntent` (`BotSpellHints.cs`, `GenericBot.Baseline.cs`).
- [x] Replace `ChampionKit.CanInitiate`'s hardcoded slot checks (`Fighter` slot 3, `Assassin` slot 2, `Tank` slot 3) with `BotIntent`-driven rules (`Finisher`, `GapClose`, `Engage`) in `GenericBot.Combat.cs`.
- [x] Migrate the 5 hardcoded entries in `ChampionKit.cs` (`Garen`, `Ashe`, `Katarina`, `Malphite`, `Janna`) into their own `CharScript` classes via `IBotChampionGuide`, leaving `ChampionKit.cs` with only `Fallback` and style helpers.
- [x] Verify existing `ChampionLab` checkpoints pass with the migrated kits and intent-based `CanInitiate`.

---

## Phase 2: Per-Spell Behavioral Hints (30 Remaining Champions)

Fill in `BotShot`, `BotWantsCast`, `BotAim`, `BotToggle`, `BotRange`, or `BotWantsRecast` where raw 4.20 spell data misleads `GenericBot`.

### 2A. High-Impact (skillshots, combos, channels, stances, dashes, or utility ultimates)

- [x] **Akali** (`Akali`) — W shroud defensive trigger, R dash target/turret safety
- [x] **Alistar** (`Alistar`) — W/Q combo safety (avoid knocking low enemies to safety), R defensive trigger
- [x] **Diana** (`Diana`) — Q curved `BotShot`, R reset / engage check, E pull range
- [x] **Draven** (`Draven`) — Q spinning axe keep-up, E `BotShot` interrupt/peel, R global `BotShot` / finisher
- [x] **Fiddlesticks** (`FiddleSticks`) — W drain channel range, R blink-channel engage/turret safety
- [x] **Galio** (`Galio`) — Q/E `BotShot`, W shield ally/self, R multi-target channel check
- [x] **Jarvan IV** (`JarvanIV`) — E→Q flag-and-drag aim/check, R terrain engage/turret check
- [x] **Malzahar** (`Malzahar`) — Q line `BotShot`, W zone `BotShot`, R suppression channel safety
- [x] **Nocturne** (`Nocturne`) — Q `BotShot`, W spellshield reactive trigger, R dive check
- [x] **Nunu** (`Nunu`) — Q consume on minions/monsters/heal, W ally buff, R channel check
- [x] **Pantheon** (`Pantheon`) — W stun gap-close safety, E cone `BotRange`, R macro/engage check
- [x] **Poppy** (`Poppy`) — E wall-stun / turret check, R defensive/all-in check
- [x] **Rammus** (`Rammus`) — Q Powerball engage/escape toggle, W defensive curl
- [x] **Trundle** (`Trundle`) — W domain placement, E pillar placement (`BotAim`), R tank-target preference
- [x] **Udyr** (`Udyr`) — Q/W/E/R stance rotation (`BotWantsCast` for Bear stun / Turtle shield / Phoenix/Tiger DPS)
- [x] **Viktor** (`Viktor`) — E laser `BotShot` / vector aim, W gravity field, R storm placement
- [x] **Wukong** (`MonkeyKing`) — W decoy defensive/escape trigger, E dash safety, R knockup engage

### 2B. Simple / Point-and-Click Audit (add light `BotWantsCast` only if testing shows miscasts)

- [x] **Evelynn** (`Evelynn`) — Q spam range, W slow-cleanse/chase, R shield/multi-hit
- [x] **Fiora** (`Fiora`) — W riposte reactive trigger, R untargetable finisher/dodge
- [x] **Garen** (`Garen`) — W defensive timing, R execute threshold check
- [x] **Jax** (`Jax`) — E counter-strike recast/defensive timing, Q leap safety
- [x] **Katarina** (`Katarina`) — E shunpo safety, R channel range/interrupt awareness
- [x] **Master Yi** (`MasterYi`) — Q Alpha Strike dodge/gap-close, W Meditate out-of-combat/defensive
- [x] **Ryze** (`Ryze`) — passive/combo cadence check
- [x] **Taric** (`Taric`) — Q heal ally/self, E stun range
- [x] **Vladimir** (`Vladimir`) — W pool reactive escape, E health-cost check
- [x] **Volibear** (`Volibear`) — Q flip engage, W bite execute (`BotWantsCast`)
- [x] **Warwick** (`Warwick`) — W attack-speed steroid, R suppression turret safety
- [x] **Xin Zhao** (`XinZhao`) — E dash safety, R knockback peel/engage
- [x] **Yorick** (`Yorick`) — R revenant ally/self target selection

---

## Phase 3: `IBotChampionGuide` for All 100 Enabled Champions

Each guide overrides only the fields that differ from defaults (`BotCombatStyle`, `BotOffenseOrder`, `BotSkillOrder`, `BotManaReserve`, `BotSpikeLevel`, `BotEscapeHealth`) inside the champion's `CharScript`.

### 3A. Tier 1 — Highest Impact (supports, combo assassins, utility/macro ults, non-Q max)

- [x] **Aatrox** (`Aatrox`) — `CharScriptAatrox` (`Fighter`, offense E→Q→R, max E→Q→W)
- [x] **Fizz** (`Fizz`) — `CharScriptFizz` (`Assassin`, offense R→Q→W→E, max E→W→Q)
- [x] **Twisted Fate** (`TwistedFate`) — `CharScriptTwistedFate` (offense W→Q, excludes R, max Q→W→E)
- [x] **Janna** (`Janna`) — migrated from `ChampionKit.cs` (`Enchanter`, offense W→Q, max E→W→Q)
- [x] **Ashe** (`Ashe`) — migrated from `ChampionKit.cs` (`Marksman`, offense W→R→Q, excludes E, max W→Q→E)
- [x] **Katarina** (`Katarina`) — migrated from `ChampionKit.cs` (`Assassin`, offense Q→E→W→R, max Q→W→E)
- [x] **Alistar** (`Alistar`) — `Tank`, hold R for defense, max Q→W→E
- [x] **Blitzcrank** (`Blitzcrank`) — `Tank`, offense Q→E→R, exclude W from offense, mana reserve
- [x] **Karma** (`Karma`) — `Enchanter`, exclude E from offense, max Q→E→W
- [x] **Kayle** (`Kayle`) — `Fighter`, exclude W/R from offense, max E→Q→W
- [x] **Leona** (`Leona`) — `Tank`, offense E→Q→R, max W→E→Q
- [x] **Morgana** (`Morgana`) — `Enchanter`, exclude E from offense, offense Q→W→R
- [x] **Nami** (`Nami`) — `Enchanter`, offense Q→W→R, exclude E from offense, max W→E→Q
- [x] **Shen** (`Shen`) — `Tank`, exclude R from offense, offense E→Q, max Q→E→W
- [x] **Sona** (`Sona`) — `Enchanter`, offense Q→R, exclude W/E from offense, max Q→W→E
- [x] **Soraka** (`Soraka`) — `Enchanter`, offense Q→E, exclude W/R from offense, max W→Q→E
- [x] **Taric** (`Taric`) — `Tank`, offense E→W→R, exclude Q from offense, max W→Q→E
- [x] **Zilean** (`Zilean`) — `Enchanter`, offense Q→W, exclude E/R from offense, max Q→W→E
- [x] **Ahri** (`Ahri`) — `Assassin`, offense E→Q→W→R, max Q→W→E
- [x] **Akali** (`Akali`) — `Assassin`, offense Q→R→E, exclude W from offense, max Q→E→W
- [x] **Diana** (`Diana`) — `Assassin`, offense Q→R→W→E, max Q→W→E
- [x] **Evelynn** (`Evelynn`) — `Assassin`, offense R→E→Q, exclude W from offense, max Q→E→W
- [x] **Kassadin** (`Kassadin`) — `Assassin`, offense R→Q→E→W, max Q→E→W
- [x] **LeBlanc** (`Leblanc`) — `Assassin`, offense Q→W→E→R, max W→Q→E
- [x] **Lee Sin** (`LeeSin`) — `Fighter`, offense Q→E→R, exclude W from offense, max Q→W→E
- [x] **Nidalee** (`Nidalee`) — `Assassin`, offense Q→W→E, max Q→E→W
- [x] **Nocturne** (`Nocturne`) — `Assassin`, offense R→Q→E, exclude W from offense, max Q→E→W
- [x] **Pantheon** (`Pantheon`) — `Fighter`, offense W→Q→E, exclude R from offense, max Q→E→W
- [x] **Shaco** (`Shaco`) — `Assassin`, offense E→W→R, exclude Q from offense, max E→Q→W
- [x] **Talon** (`Talon`) — `Assassin`, offense E→W→Q→R, max W→Q→E
- [x] **Zed** (`Zed`) — `Assassin`, offense R→W→E→Q, max Q→E→W

### 3B. Tier 2 — Mages & Marksmen (mana reserve, combo order, escape HP, level-6 spike)

- [x] **Anivia** (`Anivia`)
- [x] **Annie** (`Annie`)
- [x] **Brand** (`Brand`)
- [x] **Caitlyn** (`Caitlyn`)
- [x] **Cassiopeia** (`Cassiopeia`)
- [x] **Corki** (`Corki`)
- [x] **Draven** (`Draven`)
- [x] **Ezreal** (`Ezreal`)
- [x] **Fiddlesticks** (`FiddleSticks`)
- [x] **Graves** (`Graves`)
- [x] **Heimerdinger** (`Heimerdinger`)
- [x] **Jinx** (`Jinx`)
- [x] **Karthus** (`Karthus`)
- [x] **Kennen** (`Kennen`)
- [x] **Kog'Maw** (`KogMaw`)
- [x] **Lux** (`Lux`)
- [x] **Malzahar** (`Malzahar`)
- [x] **Miss Fortune** (`MissFortune`)
- [x] **Mordekaiser** (`Mordekaiser`)
- [x] **Orianna** (`Orianna`)
- [x] **Rumble** (`Rumble`)
- [x] **Ryze** (`Ryze`)
- [x] **Sivir** (`Sivir`)
- [x] **Swain** (`Swain`)
- [x] **Syndra** (`Syndra`)
- [x] **Teemo** (`Teemo`)
- [x] **Tristana** (`Tristana`)
- [x] **Twitch** (`Twitch`)
- [x] **Urgot** (`Urgot`)
- [x] **Vayne** (`Vayne`)
- [x] **Veigar** (`Veigar`)
- [x] **Vel'Koz** (`Velkoz`)
- [x] **Viktor** (`Viktor`)
- [x] **Vladimir** (`Vladimir`)
- [x] **Xerath** (`Xerath`)

### 3C. Tier 3 — Fighters, Divers & Tanks

- [x] **Garen** (`Garen`) — migrated from `ChampionKit.cs`
- [x] **Malphite** (`Malphite`) — migrated from `ChampionKit.cs`
- [x] **Amumu** (`Amumu`)
- [x] **Cho'Gath** (`Chogath`)
- [x] **Dr. Mundo** (`DrMundo`)
- [x] **Fiora** (`Fiora`)
- [x] **Galio** (`Galio`)
- [x] **Gangplank** (`Gangplank`)
- [x] **Gragas** (`Gragas`)
- [x] **Irelia** (`Irelia`)
- [x] **Jarvan IV** (`JarvanIV`)
- [x] **Jax** (`Jax`)
- [x] **Maokai** (`Maokai`)
- [x] **Master Yi** (`MasterYi`)
- [x] **Nasus** (`Nasus`)
- [x] **Nunu** (`Nunu`)
- [x] **Olaf** (`Olaf`)
- [x] **Poppy** (`Poppy`)
- [x] **Rammus** (`Rammus`)
- [x] **Renekton** (`Renekton`)
- [x] **Riven** (`Riven`)
- [x] **Sejuani** (`Sejuani`)
- [x] **Shyvana** (`Shyvana`)
- [x] **Singed** (`Singed`)
- [x] **Sion** (`Sion`)
- [x] **Skarner** (`Skarner`)
- [x] **Trundle** (`Trundle`)
- [x] **Tryndamere** (`Tryndamere`)
- [x] **Udyr** (`Udyr`)
- [x] **Volibear** (`Volibear`)
- [x] **Warwick** (`Warwick`)
- [x] **Wukong** (`MonkeyKing`)
- [x] **Xin Zhao** (`XinZhao`)
- [x] **Yorick** (`Yorick`)

---

## Phase 4: `BotDamage` for High-Variance Champions

`FightEstimate` falls back to a generic formula when `BotDamage` is omitted. Add `BotDamage` (and `BotDamageType`) first for champions whose real burst differs sharply from the generic estimate (executes, true damage, %HP damage, infinite scalers, multi-hit ultimates).

### Already Implemented (14)

- [x] **Aatrox**, **Annie**, **Caitlyn**, **Janna**, **Leona**, **Lux**, **Malphite**, **Maokai**, **Master Yi**, **Miss Fortune**, **Mordekaiser**, **Rammus**, **Shaco**, **Viktor**

### Priority Additions (executes, true damage, %HP, or burst-heavy kits)

- [x] **Ahri** (`Ahri`) — Q true-damage return + R multi-cast burst
- [x] **Akali** (`Akali`) — Q mark proc + R burst
- [x] **Brand** (`Brand`) — passive %HP burn + R bounces
- [x] **Cho'Gath** (`Chogath`) — R true-damage execute
- [x] **Dr. Mundo** (`DrMundo`) — Q %current-HP cleaver
- [x] **Evelynn** (`Evelynn`) — R %current-HP burst
- [x] **Fizz** (`Fizz`) — W missing-HP + R shark burst
- [x] **Garen** (`Garen`) — R missing-HP execute (including `[CUSTOM]` kill-scaling bonus)
- [x] **Katarina** (`Katarina`) — R channel burst
- [x] **Kog'Maw** (`KogMaw`) — Q/E/R 4.20 champion-bonus scaling
- [x] **LeBlanc** (`Leblanc`) — Q mark + R mimic burst
- [x] **Nasus** (`Nasus`) — Q Siphoning Strike stack damage
- [x] **Olaf** (`Olaf`) — E true damage
- [x] **Syndra** (`Syndra`) — R sphere-count scaling
- [x] **Talon** (`Talon`) — full combo burst
- [x] **Veigar** (`Veigar`) — R AP-scaling burst
- [x] **Vel'Koz** (`Velkoz`) — Q/W/E/R laser burst
- [x] **Volibear** (`Volibear`) — W missing-HP bite
- [x] **Zed** (`Zed`) — R Death Mark pop

---

## Phase 5: Signature Mechanics Pass (`BotDesiredStep`, Smart Aim & Precision Recasts)

- [x] Add crash-safe `BotDesiredStep(AttackableUnit? target)` to `IBotChampionGuide`, `CCharScript`, `GenericBot.Baseline.cs`, `GenericBot.Attack.cs`, and `GenericBot.Combat.cs` (ignored when fleeing/recalling, unwalkable, >750u, or under an enemy turret).
- [x] **Draven** (`Draven`) — tracks landing spinning axe reticles in `Draven.AxeState` and steps onto them via `BotDesiredStep`.
- [x] **Olaf** (`Olaf`) — steps onto his grounded Undertow axe via `BotDesiredStep` to reset Q.
- [x] **Heimerdinger** (`Heimerdinger`) — steps toward the centroid of his active H-28G turrets via `BotDesiredStep` when pressured by an enemy champion.
- [x] **Orianna** (`Orianna`) — Ball-centered `BotWantsCast` for W and R (`OriannaKit.GetBallPos`), plus clustered-enemy Q `BotAim`.
- [x] **Syndra** (`Syndra`) — E `BotAim` aims through aligned active Dark Spheres toward the enemy for long-range stuns.
- [x] **Zed** (`Zed`) — W2/R2 `BotWantsRecast` swaps back to safer shadows when low/under turret/surrounded, or swaps in for lethal finishes.
- [x] **LeBlanc** (`Leblanc`) — W2/RW2 `BotWantsRecast` snaps back to safer pads when low/under turret/surrounded or after Q+E are spent in melee.
- [x] **Anivia** (`Anivia`) — Q2 `BotWantsRecast` detonates the tick an enemy champion enters the orb stun radius.
- [x] **Lux** (`Lux`) — E2 `BotWantsRecast` detonates as soon as an enemy champion is inside the Lucent Singularity zone.
- [x] **Gragas** (`Gragas`) — Q2 `BotWantsRecast` lets barrels ferment while enemies stay centered, and pops immediately when fermented, low HP, or near the edge.
- [x] **Azir** (`Azir`) — `CharScriptAzir` guide (`Mage`, W→Q→E max unlocking W at lvl 1, W→Q→R offense), `BotDesiredStep` (850u servant leash + 625u Sun Disc ruin / active tower zone), bot-only auto-`RaiseSunDisc`, Q aggressive reposition + Q+E escape prep, E escape-only dash to safest servant, R reactive peel/wall, and `BotIntent`/`BotDamage` on all 4 spells.

---

## Verification Workflow

- [x] Build in `Game-Sandbox` via `powershell -ExecutionPolicy Bypass -File tools/deploy.ps1` after each batch.
- [x] Run targeted `Server/ChampionLab` scenarios/checkpoints (max 4 parallel processes) for touched champions to confirm no hint exceptions, stuck casts, or worse KDA/CS.
- [ ] Update each champion's entry in [CHAMPIONS.md](CHAMPIONS.md) with a one-line `Bot hints:` summary when its hints/guide are added.
- [ ] Human playtest for final feel (headless tests do not prove visuals or fun).
