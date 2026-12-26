# Champion Implementation & Quality Plan (Patch 4.20)

Updated 2026-12-25. The audit itself was made on 2026-12-24 at `main` commit `172471eb`; line numbers refer to that code.
See [CHAMPIONS_ROADMAP.md](CHAMPIONS_ROADMAP.md) for the work order.

## Where We Are (2026-12-25)

**Batch 1 is on `main`. Batches 2 to 8 are on `sandbox`, tested headless, waiting for a play-test.** Work goes in small batches. Each one is reviewed, tested and committed to `sandbox` before the next starts. It moves to `main` when you say so.

**Game rule (yours, 2026-12-25): no champion ability has a cooldown above 60 seconds, at any rank, passives included.** It wins over every 4.20 value in this plan. The engine enforces it for Q, W, E and R of all champions (`Spell.MaxAbilityCooldown`), and `WireCooldownTests` checks it. Passives with their own timer are set in their scripts. Cooldown reduction still applies on top. Items and summoner spells are not affected.

**What "tested headless" means:** damage, cooldowns, hits and crashes are checked without the game client. Animations, projectiles and effects are not. Only a play-test can confirm how a champion looks, so no champion counts as done before yours.

| Batch | Contents | State |
| --- | --- | --- |
| 1 | Engine, attack and missile fixes; Volibear, Taric, Fiora, Mordekaiser, Caitlyn | Done, on `main`. Caitlyn play-tested |
| 2 | 60 second rule; spell shield fix; Twisted Fate, Annie, Ashe, Jinx, Kog'Maw, Xerath, Vladimir, Swain, Talon, Zed | On `sandbox`, awaiting play-test |
| 3 | Remaining engine fixes; Gangplank, Skarner, Sion, Rammus, Twitch, Nami, Nasus, Ahri, Fizz, Syndra | On `sandbox`, awaiting play-test |
| 4 | Riven, Master Yi, Malzahar, Heimerdinger, Karma, Nunu, Udyr, Sivir, Rumble, Morgana | On `sandbox`, awaiting play-test |
| 5 | Lux, Malphite, Maokai, Garen, Kennen, Galio, Brand, Anivia, Singed, Graves, Ezreal | On `sandbox`, awaiting play-test |
| 6 | Shyvana, LeBlanc, Shaco, Yorick, Orianna, Jarvan IV, Alistar, Wukong, Diana, Nocturne | On `sandbox`, awaiting play-test |
| 7 | Jax, Kayle, Leona, Sejuani, Akali, Amumu | On `sandbox`, awaiting play-test |
| 8 | Olaf, Draven, Aatrox, with your custom abilities (see below) | On `sandbox`, awaiting play-test |
| Next | Your play-test of every champion in order, then the bugs from your notes. Already known: Ezreal Q, Twisted Fate W | Waiting for you |
| 9+ | The other 36 enabled champions, about 5 at a time, Lee Sin first | Not started |

**Custom abilities you confirmed (2026-12-26), do not "correct" them to 4.20:**
- Olaf Q: the axe stays on the ground; the recall is free, the axe shakes for 1 second first and deals 50% damage on the way back.
- Olaf R: lightning on up to 3 enemies, 6 times. Olaf E: lightning with true damage.
- Aatrox R: minions and jungle camps flee; he grows 25%. Aatrox passive: every 60 seconds, and he can walk, untouchable, while he revives.
- Draven passive: Wicked Blades is the default.

The 21 champions disabled in the launcher are left alone.

**Shared engine work**
- [x] On `main`: Phase 0 (0.1 to 0.11), with tests.
- [x] On `main`: attack and missile fixes. Stops are sent before the attack or cast; missiles start where and when they launch; ten skillshots have their wind-up back; bounces and returning missiles are described correctly.
- [x] On `main`: crashes when a level 18 champion dies, when Nidalee learns R at level 1, and when attack range has a bonus.
- [x] On `main`: `Server/ChampionLab`, a headless tool that tests one champion in a scripted scene.
- [x] On `sandbox`: spell shields (Banshee's Veil, Sivir E, Nocturne W) block the spell that breaks them. Summoner spells and empowered attacks no longer use them up.
- [x] On `sandbox`: 60 second limit on ability cooldowns.
- [x] On `sandbox`: each hit has its own crit, miss or dodge; piercing attacks (Twitch R) fly to full range; bouncing attacks skip allies; placed wards lose 1 health per basic attack and nothing to abilities; heat and fury start empty; override attacks get their rank; missiles tell the client their real speed; lab turrets can be damaged.
- [x] On `sandbox`: stack bonuses no longer grow with the square of the stacks (Graves, Ezreal, Poppy, Volibear, Corki, Evelynn, Cho'Gath). They were far too strong before.
- [x] On `sandbox`: spells that deal attack damage (Gangplank Q) are blocked by spell shields; dying during a channel still costs its cooldown.
- [ ] Left alone on purpose: the client's charge release message (Xerath Q, Sion Q) cannot be tested without the client, so check holding and releasing Q in a play-test. A spell queued while its slot is disabled can stop a dash (`ObjAIBase.cs`, next to the walking code you tuned). `Move` ignores the ideal distance, so some old knockbacks may push too far. Bonus maximum health gives no current health. Casting a spell during your own dash stops it short; Shyvana R, LeBlanc W and Jarvan IV R therefore refuse casts until they land.

**Batch 1 test results:** the regression suite passes (794 checks). Smoke tests of all 101 enabled champions ran without exceptions, before the recall planner commit was added; 12 were repeated after it. The 10-bot matches also ran without exceptions, up to about 4.5 minutes of game time. Nothing was checked in the game client.

**Batch 2 test results:** the regression suite passes, also together with the Lee Sin and buff changes on `sandbox`. All 101 enabled champions ran headless without exceptions or stuck states. Nothing was checked in the game client. The play-test points are under each champion ("Play-test").

**Batches 3 to 8 test results:** the same checks as batch 2, all passed.

**Play-test for batch 1**
- [ ] Ranged and melee attacks after walking in, and while kiting: the champion stops before the attack animation starts.
- [ ] Projectiles leave from the champion and hit when they should, including returning ones (Sivir Q, Draven R).
- [ ] Ezreal Q, Blitzcrank Q, Brand Q and Dr. Mundo Q play their throw animation, with a short stop of about 0.25 s.
- [ ] Caitlyn R: another enemy champion in the way takes the bullet, and it disappears there. Headshot damage.
- [ ] Fiora R: the strikes and the end position. W does not block turrets.
- [ ] Mordekaiser R: the ghost rises, and R or Alt + right-click controls it.
- [ ] Volibear Q fling animation; W and R effects.
- [ ] Taric Q on himself shows the heal; W armor effect.

**Decisions for you**
- [ ] Olaf, Draven and Aatrox: not changed. The list of your custom behaviour was not produced yet.
- [x] Twisted Fate R cooldown: stays 60 s (60 second rule).
- [ ] Fiora R bonus AD ratio: 0.75 kept. This plan says 0.9; Riot's 4.20 data says 1.2.
- [ ] Mordekaiser Q: uses total AD; Riot's 4.20 data says bonus AD. The damaging aura on his R ghost was removed.
- [ ] Morgana R: tether break range 625 kept. This plan says 1050.
- [ ] Nasus: the bots' automatic last-hit Q was kept as custom.
- [ ] Skillshots such as Ezreal Q now stop the caster for about 0.25 s, as their wind-up requires. On `main` since batch 1.

## Context & Legend

On 2026-12-23, all 101 previously existing/legacy champions (Groups 1–7) were consolidated/rewritten into `Server/Content/Chronobreak-Scripts/Characters/` so they compile cleanly with zero `CBProject-Converted` primary-spell fallbacks, while the 21 post-Sejuani champions (Group 8) were left untouched and disabled in `Launcher/ChampionCatalog.cs`. Compiling cleanly is only the baseline — this cold audit read all **101 champion folders (~64,400 lines of C#)** plus `GameClient/DATA` `.ini` files, `fontconfig_en_US.txt`, `ContentCache.json`, and core `GameServerLib` helpers to expose real bugs, missing mechanics, VFX gaps, and cross-cutting engine traps.

> [!NOTE] **Checkbox legend**
> - **Champion heading** (`### [ ] Name`): `[x]` only when the fix is on `sandbox` or `main` and checked in the game client. So far: Caitlyn.
> - **Ability** (Passive / Q / W / E / R): `[x]` means fixed or found correct by the 12-25 work. For champions not worked on, it means the 12-24 audit found the code clean.
> - **Pending To-Do:** `[x]` means done, or shown to be unnecessary. These were matched from each champion's work record, not re-checked one by one.
> - The bug text under each ability is the original audit and describes the code before the fixes. The **Progress** lines are newer.

## Roster Summary

| Category | Count | Share |
| --- | ---: | ---: |
| **Solid baseline** | 22 | 18.0% |
| **Needs fixes** | 64 | 52.5% |
| **Major gaps / critical bugs** | 15 | 12.3% |
| **Unimplemented (Group 8)** | 21 | 17.2% |
| **Total** | **122** | **100%** |

- **Abilities:** 358 of 617 ticked (129 at the audit).
- **To-dos:** 228 of 541 ticked; 313 open, of which 210 belong to the 101 enabled champions.

## Cross-Cutting Engine Bugs (Fix Once, Help Many Champions)

> Audit text from 12-24. See "Where We Are" for what has been fixed.

Several high-impact bugs live in `Server/GameServerLib` rather than individual champion files. Fixing these first clears dozens of per-champion bugs cleanly:

| Priority | Location | Issue | Confirmed Affected Champions |
| --- | --- | --- | --- |
| **P0** | `AttackableUnit.cs:797-799` | `OnTakeDamage` fires *after* shields and HP subtraction; mutating `ref damageAmount` inside it is a **dead no-op**. | **Swain** E (`:449`), **Talon** E (`:466`), **Vladimir** R (`:360`); **Zed** R (`:598`) records post-mitigation/post-shield damage instead of pre-mitigation. |
| **P0** | `Functions.cs:2027-2034` | 4-arg `RemoveShield(unit, amount, magic, phys)` calls `unit.SetShield(phys, magic, 0, true)`, **zeroing ALL matching shields** (Barrier, Locket, Janna E, etc.). | **Blitzcrank** (`:249`), **Janna** (`:466`), **JarvanIV** (`:437`), **Kassadin** (`:330`), **Lux** (`:451`), **Malphite** (`:429`), **Morgana** (`:268`), **Udyr** (`:473`). |
| **P0** | `Functions.CS.cs:19-34` | `ExecutePeriodically` compares against `Game.Time.GameTime` (milliseconds), while `GetTime()`/`GetGameTime()` return **seconds**. Initializing `lastTick = GetGameTime()` causes immediate double-ticks. | **Malzahar** W/E (`:533, :605`), **Singed** Q/W (`:232, :307, :365, :435`), **Warwick** E (`:397`). Also note `executeImmediately: true` adds an extra `t=0` tick on fixed-duration DoTs (`Tristana` E, `Udyr` Q/R, `Urgot` E, `Vladimir` W, `Gangplank` P). |
| **P0** | `Functions.StatusFlags.cs:10-23`, `AttackableUnit.cs:1008` | `SetStatus` only scopes flags to `BBBuffScript`, not C# `BuffScript`. Calling `SetCanMove(true)`, `SetStunned(false)`, `SetGhosted(false)`, `SetStealthed(false)`, etc. in `OnDeactivate` clobbers overlapping CC/status buffs. | Widespread across C# champions (e.g., Aatrox, Ahri, Akali, Alistar, Amumu, Anivia, Annie, Ashe, Azir, Blitzcrank, Caitlyn, Cassiopeia, Chogath, Fizz, Gragas, Graves, Janna, JarvanIV, Kennen, LeeSin, Leblanc, Lux, Malphite, Malzahar, Maokai, MonkeyKing, Morgana, Nami, Nocturne, Orianna, Rammus, Riven, Syndra, Talon, Teemo, Tristana, TwistedFate, Twitch, Udyr, Urgot, Vayne, Volibear, Warwick, Xerath, XinZhao, Zilean). |
| **P1** | `Functions.Stats.cs:35-38`, `BaseStats.cs:24` | `IncPercentPhysicalDamageMod` calls `AttackDamage.IncPercentBonus`, multiplying **bonus AD only** (not total AD). | **Riven** R (+20% total AD), **MasterYi** E passive (+10% AD), **Malzahar** grown Voidling (+50% AD). |
| **P1** | `AttackableUnit.cs:784` vs `:795` | `OnPreDamage` runs *before* `ConsumeShields`, so lethal hits absorbed by shields falsely trigger revive/save effects. | **Yorick** R (`:571`), **Zilean** R (`:340`). |
| **P1** | `Functions.cs:1280` | `SetTargetingType` is an empty stub. | **Anivia** Q & R recast targeting. |
| **P1** | `Functions.cs:953-959` | `CanSeeTarget` always returns `true` (fog-of-war / stealth radar). | **Vayne** P, **Nidalee** P, **MonkeyKing** P, **Volibear** Q, **Warwick** E, **Evelynn** P, **Chogath** R marker, plus **Kha'Zix** P when implemented. |
| **P1** | `Functions.cs:1797` | `GetNearestPassablePosition` is a no-op (`return position;`). | **TwistedFate** R (`Gate`), plus any future wall-clamp helpers. |
| **P1** | `ContentManager.cs:460` | `GetSpellData()` returns shared cached `SpellData` instances; mutating them leaks across all copies and future matches. | **Syndra** R rank 3 (`CharScriptSyndra.cs:45-46`). |
| **P1** | `Spell.cs` / `AffectMinions` | Wards inherit from `Minion` (`IsWard == true`), so AoE/on-hit scripts that skip `BaseTurret`/`ObjBuilding` still hit, slow, stun, or consume procs on wards. | Widespread (~50+ champions). Add a shared `IsWard` / `IsStructure` guard helper. |
| **P1** | `Functions.CS.cs:215` | `GetUnitsInRectangle` is marked `very approximate`; `IsInFront` is a **180° hemisphere** (not a narrow cone). | **JarvanIV** E-Q (`GetUnitsInRectangle`), **Corki** E (`IsInFront`). |
| **P2** | Static mutable state (53 champions) | `static Dictionary`/`HashSet`/`List` (or global `static` fields) never clean up on match end/disconnect, and some collide in mirror matches or overlapping casts. | Worst: **Fiora** (`StruckDanceTargets`), **Vayne** (`VayneCondemnCast.From`, `SpellBuffClear`), **Mordekaiser** (`QSplash`), **Ahri** (5 dicts), **Diana** (5 dicts), **Zed** (5 dicts), **Talon** (5 dicts), **Graves**, **Nami**, **Twitch**, **Jinx**, **Ezreal** (shared instance fields). |
| **P2** | `Functions.Stats.cs` (`GetFlatCritDamageMod`) | Returns `CriticalDamage.Total` (base `2.0`), not bonus crit damage. | **Gangplank** Q (`Parley` deals 4.0× / 4.5× crits). |
| **P2** | `AttackableUnit.cs:595` | `OnHeal` skips `AddHealthType.RGEN` (passive HP5 regen / lifesteal path differences). | **Olaf** W, **Vladimir** E, **Katarina** R / **Tristana** E Grievous Wounds. |

## Highest-Priority Single-Champion Bugs Spotlight

If picking the worst confirmed bugs first before going alphabetically:

1. **Annie** — `InfernalGuardianBurning.OnUpdateStats` calls `IncMaxHealth(..., true)` every tick (+900/+1800 HP continuously); Q/W/R stun-consuming casts grant a Pyromania stack (3-spell stuns); `AnnieTibbersBasicAttack` falls back to `CBProject-Converted`.
2. **Ashe** — `FrostArrow` passes `GetTotalAttackDamage` + `physicalDamageRatio: 1` (double-counts all Bonus AD).
3. **Caitlyn** — `Ace in the Hole` uses `SpellTargetMissile` and cannot be body-blocked by enemy champions.
4. **Fiora** — `FioraBasicAttack2` drops all bonus AD; `FioraFlurryDummy` doesn't multiply MS by stacks; global `StruckDanceTargets`; R cancels if primary dies; W parries turrets & small minions.
5. **Gangplank** — `Parley` crits deal 4.0× (4.5× with IE) instead of 2.0× (2.5×).
6. **Heimerdinger** — W rockets & E grenades use invisible `TestCube` dummies with zero projectile VFX; R flat cost reductions can go negative.
7. **Jinx** — `JinxQAttack` (Fishbones rockets) deals `BaseAD` only (drops all bonus AD and crits).
8. **Kog'Maw** — `KogMawBioArcaneBarrageAttack` (W) deals `BaseAD` only (drops all bonus AD).
9. **Mordekaiser** — W can be cast on enemies (buffing their resists); R misses +20% AP/AD buff, enhanced ghost stats, and R2 control (keeps bogus legacy Sunfire aura).
10. **Rammus** — Powerball self-roots Rammus on impact (`ApplyRoot(attacker, owner, 0.5f)`).
11. **Sion** — R leaves human players stuck channeling up to 8s (`StopChanneling` gated behind `if (sion.IsBot)`).
12. **Skarner** — Q (`SkarnerVirulentSlash`) stacks 9× at 3 stacks (+144% AS / +54% MS instead of +48% / +18%).
13. **Taric** — `ShatterAura` applies to Taric himself (self-referential armor feedback); Q refund double-fires (5s on champ AA instead of 2s).
14. **Twisted Fate** — Exact post-ult lag/stuck root cause: `Gate.OnDeactivate` teleports before `FinishRemoval` restores `CanMove|CanAttack`, swaps slot 3 mid-`EndCast`, leaves Q/R slots stuck on death; 60s CD instead of 180/150/120s; no 5500u range cap.
15. **Twitch** — R (`TwitchSprayandPrayAttack`) passes `spellDamageRatio = 1`, adding 100% AP as physical damage to every ult auto; per-owner bolt hit tracking breaks overlapping bolts.
16. **Volibear** — Q, W, and R `OnHitUnit` hooks all omit `DAMAGE_SOURCE_ATTACK` (spells trigger Q fling, W stacks, and R chain lightning).
17. **Xerath** — Q fires on CC interrupt and ignores release aim; E is cast-time hitscan; R charges 100 mana/shot and can't cancel by moving.
18. **Zed** — Q omits 60% passthrough reduction; R records post-mitigation/post-shield damage and pops even when cleansed.
19. **Confirmed missing `.troy` assets in live code (2):** `Nunu` (`Consume_tar.troy` → `yeti_Consume_tar.troy`) and `Udyr` (`PhoenixBreath_cas.troy` → `Udyr_PhoenixBreath_cas.troy`). *(Note: Sivir's 5 flagged names exist only in comments.)*

## Workflow & Testing Plan (One Champion at a Time)

1. **Worktree setup:** Work in `Game-Sandbox` (`sandbox` branch), following `AGENTS.md`. First time in a worktree, run `powershell -ExecutionPolicy Bypass -File tools/setup.ps1 -NoClient` to create local `Settings/` and build `Runtime/Server`. Never build into `Game-Main/Runtime/Server` from a side worktree.
2. **Pick one champion** from the Master Progress Tracker below (or knock out P0 cross-cutting engine fixes first so each champion diff stays small).
3. **Fix code + check `.ini`/`.troy` data** in `Server/Content/Chronobreak-Scripts/Characters/<Id>/`. Prefer `ConditionalWeakTable` over `static Dictionary`, guard `IsWard`/`ObjBuilding`/`HIT_Dodge`/`HIT_Miss`/`IsDead`, call `BreakSpellShields` where appropriate, and keep any bot-only AI tweaks (`IBotSpellHints`) separate from ability mechanics (note `main` at `27c566f3` already includes bot aim hints across ~50 champions).
4. **Headless smoke test** (optional per champion — great for verifying math, cooldowns, stacks, zero exceptions, and no stuck states):
   - Build to `Game-Sandbox/Runtime/Server` and launch a short headless match with just the target champion + 1 ally/enemy (`dotnet Runtime\Server\GameServerConsole.dll --config <temp-config.json> --port <port> --headless <seconds>`).
   - Run `Server/BotRegression` if you touch `GameServerLib` (see `Server/BotRegression/README.md`).
   - **Reminder:** bots do not use the game client. A headless match cannot prove a player's key press, recast UX, animation, HUD counter, or visual particle looks right — mark those for user playtest.
5. **Update this document:** flip resolved abilities & to-do items to `[x]`, and flip the champion heading to `[x]` only once code fixes are committed **and** user-verified (or clearly noted as `code done, awaiting client check`).

## Master Progress Tracker (All 122 Champions)

| Done | Champion | ID | Audit status (12-24) | Progress (12-25) | Abilities `[x]`/`total` | Open To-Dos |
| :---: | --- | --- | --- | --- | :---: | ---: |
| [ ] | [Aatrox](#aatrox-aatrox) | `Aatrox` | Solid baseline | On sandbox, awaiting play-test | 3/5 | 4 |
| [ ] | [Ahri](#ahri-ahri) | `Ahri` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Akali](#akali-akali) | `Akali` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Alistar](#alistar-alistar) | `Alistar` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Amumu](#amumu-amumu) | `Amumu` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Anivia](#anivia-anivia) | `Anivia` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Annie](#annie-annie) | `Annie` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Ashe](#ashe-ashe) | `Ashe` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Azir](#azir-azir) | `Azir` | Solid baseline | Started, not finished | 0/5 | 5 |
| [ ] | [Blitzcrank](#blitzcrank-blitzcrank) | `Blitzcrank` | Solid baseline | Started, not finished | 2/5 | 4 |
| [ ] | [Brand](#brand-brand) | `Brand` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Braum](#braum-braum) | `Braum` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [x] | [Caitlyn](#caitlyn-caitlyn) | `Caitlyn` | Major gaps / critical bugs | On main, play-tested | 5/5 | 0 |
| [ ] | [Cassiopeia](#cassiopeia-cassiopeia) | `Cassiopeia` | Solid baseline | Not started | 2/5 | 3 |
| [ ] | [Cho'Gath](#chogath-chogath) | `Chogath` | Solid baseline | Not started | 1/5 | 4 |
| [ ] | [Corki](#corki-corki) | `Corki` | Needs fixes | Not started | 1/5 | 5 |
| [ ] | [Darius](#darius-darius) | `Darius` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Diana](#diana-diana) | `Diana` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Dr. Mundo](#dr-mundo-drmundo) | `DrMundo` | Solid baseline | Not started | 2/5 | 3 |
| [ ] | [Draven](#draven-draven) | `Draven` | Solid baseline | On sandbox, awaiting play-test | 1/5 | 3 |
| [ ] | [Elise](#elise-elise) | `Elise` | Unimplemented (Group 8) | Out of scope (disabled) | 0/6 | 5 |
| [ ] | [Evelynn](#evelynn-evelynn) | `Evelynn` | Needs fixes | Not started | 1/5 | 5 |
| [ ] | [Ezreal](#ezreal-ezreal) | `Ezreal` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Fiddlesticks](#fiddlesticks-fiddlesticks) | `FiddleSticks` | Needs fixes | Not started | 1/5 | 4 |
| [ ] | [Fiora](#fiora-fiora) | `Fiora` | Major gaps / critical bugs | On main, awaiting play-test | 5/5 | 1 |
| [ ] | [Fizz](#fizz-fizz) | `Fizz` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Galio](#galio-galio) | `Galio` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Gangplank](#gangplank-gangplank) | `Gangplank` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Garen](#garen-garen) | `Garen` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Gnar](#gnar-gnar) | `Gnar` | Unimplemented (Group 8) | Out of scope (disabled) | 0/6 | 5 |
| [ ] | [Gragas](#gragas-gragas) | `Gragas` | Needs fixes | Started, not finished | 0/5 | 5 |
| [ ] | [Graves](#graves-graves) | `Graves` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Hecarim](#hecarim-hecarim) | `Hecarim` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Heimerdinger](#heimerdinger-heimerdinger) | `Heimerdinger` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Irelia](#irelia-irelia) | `Irelia` | Needs fixes | Not started | 2/5 | 4 |
| [ ] | [Janna](#janna-janna) | `Janna` | Solid baseline | Not started | 2/5 | 5 |
| [ ] | [Jarvan IV](#jarvan-iv-jarvaniv) | `JarvanIV` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Jax](#jax-jax) | `Jax` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Jayce](#jayce-jayce) | `Jayce` | Unimplemented (Group 8) | Out of scope (disabled) | 0/6 | 5 |
| [ ] | [Jinx](#jinx-jinx) | `Jinx` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Kalista](#kalista-kalista) | `Kalista` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 4 |
| [ ] | [Karma](#karma-karma) | `Karma` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Karthus](#karthus-karthus) | `Karthus` | Solid baseline | Not started | 1/5 | 4 |
| [ ] | [Kassadin](#kassadin-kassadin) | `Kassadin` | Solid baseline | Not started | 1/5 | 4 |
| [ ] | [Katarina](#katarina-katarina) | `Katarina` | Needs fixes | Not started | 0/5 | 3 |
| [ ] | [Kayle](#kayle-kayle) | `Kayle` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Kennen](#kennen-kennen) | `Kennen` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Kha'Zix](#khazix-khazix) | `Khazix` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Kog'Maw](#kogmaw-kogmaw) | `KogMaw` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [LeBlanc](#leblanc-leblanc) | `Leblanc` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Lee Sin](#lee-sin-leesin) | `LeeSin` | Needs fixes | Not started | 1/5 | 6 |
| [ ] | [Leona](#leona-leona) | `Leona` | Needs fixes | On sandbox, awaiting play-test | 4/5 | 1 |
| [ ] | [Lissandra](#lissandra-lissandra) | `Lissandra` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Lucian](#lucian-lucian) | `Lucian` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Lulu](#lulu-lulu) | `Lulu` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Lux](#lux-lux) | `Lux` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Malphite](#malphite-malphite) | `Malphite` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Malzahar](#malzahar-malzahar) | `Malzahar` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Maokai](#maokai-maokai) | `Maokai` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Master Yi](#master-yi-masteryi) | `MasterYi` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Miss Fortune](#miss-fortune-missfortune) | `MissFortune` | Solid baseline | Not started | 1/5 | 3 |
| [ ] | [Mordekaiser](#mordekaiser-mordekaiser) | `Mordekaiser` | Major gaps / critical bugs | On main, awaiting play-test | 5/5 | 1 |
| [ ] | [Morgana](#morgana-morgana) | `Morgana` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Nami](#nami-nami) | `Nami` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Nasus](#nasus-nasus) | `Nasus` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Nautilus](#nautilus-nautilus) | `Nautilus` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Nidalee](#nidalee-nidalee) | `Nidalee` | Needs fixes | Not started | 1/8 | 6 |
| [ ] | [Nocturne](#nocturne-nocturne) | `Nocturne` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Nunu](#nunu-nunu) | `Nunu` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Olaf](#olaf-olaf) | `Olaf` | Solid baseline | On sandbox, awaiting play-test | 3/5 | 3 |
| [ ] | [Orianna](#orianna-orianna) | `Orianna` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Pantheon](#pantheon-pantheon) | `Pantheon` | Needs fixes | Not started | 2/5 | 5 |
| [ ] | [Poppy](#poppy-poppy) | `Poppy` | Solid baseline | Not started | 2/5 | 3 |
| [ ] | [Quinn](#quinn-quinn) | `Quinn` | Unimplemented (Group 8) | Out of scope (disabled) | 0/6 | 5 |
| [ ] | [Rammus](#rammus-rammus) | `Rammus` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Renekton](#renekton-renekton) | `Renekton` | Needs fixes | Not started | 1/5 | 5 |
| [ ] | [Rengar](#rengar-rengar) | `Rengar` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Riven](#riven-riven) | `Riven` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Rumble](#rumble-rumble) | `Rumble` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Ryze](#ryze-ryze) | `Ryze` | Solid baseline | Not started | 1/5 | 2 |
| [ ] | [Sejuani](#sejuani-sejuani) | `Sejuani` | Needs fixes | On sandbox, awaiting play-test | 4/5 | 0 |
| [ ] | [Shaco](#shaco-shaco) | `Shaco` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Shen](#shen-shen) | `Shen` | Solid baseline | Not started | 5/5 | 3 |
| [ ] | [Shyvana](#shyvana-shyvana) | `Shyvana` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Singed](#singed-singed) | `Singed` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Sion](#sion-sion) | `Sion` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Sivir](#sivir-sivir) | `Sivir` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Skarner](#skarner-skarner) | `Skarner` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Sona](#sona-sona) | `Sona` | Needs fixes | Not started | 1/5 | 3 |
| [ ] | [Soraka](#soraka-soraka) | `Soraka` | Solid baseline | Not started | 1/5 | 2 |
| [ ] | [Swain](#swain-swain) | `Swain` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Syndra](#syndra-syndra) | `Syndra` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Talon](#talon-talon) | `Talon` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Taric](#taric-taric) | `Taric` | Needs fixes | On main, awaiting play-test | 5/5 | 0 |
| [ ] | [Teemo](#teemo-teemo) | `Teemo` | Needs fixes | Not started | 2/5 | 5 |
| [ ] | [Thresh](#thresh-thresh) | `Thresh` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Tristana](#tristana-tristana) | `Tristana` | Solid baseline | Not started | 4/5 | 4 |
| [ ] | [Trundle](#trundle-trundle) | `Trundle` | Needs fixes | Not started | 1/5 | 5 |
| [ ] | [Tryndamere](#tryndamere-tryndamere) | `Tryndamere` | Solid baseline | Not started | 3/5 | 3 |
| [ ] | [Twisted Fate](#twisted-fate-twistedfate) | `TwistedFate` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Twitch](#twitch-twitch) | `Twitch` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Udyr](#udyr-udyr) | `Udyr` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Urgot](#urgot-urgot) | `Urgot` | Solid baseline | Not started | 3/5 | 3 |
| [ ] | [Varus](#varus-varus) | `Varus` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Vayne](#vayne-vayne) | `Vayne` | Needs fixes | Not started | 2/5 | 4 |
| [ ] | [Veigar](#veigar-veigar) | `Veigar` | Solid baseline | Not started | 3/5 | 3 |
| [ ] | [Vel'Koz](#velkoz-velkoz) | `Velkoz` | Needs fixes | Not started | 0/5 | 6 |
| [ ] | [Vi](#vi-vi) | `Vi` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Viktor](#viktor-viktor) | `Viktor` | Needs fixes | Not started | 1/5 | 6 |
| [ ] | [Vladimir](#vladimir-vladimir) | `Vladimir` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Volibear](#volibear-volibear) | `Volibear` | Needs fixes | On main, awaiting play-test | 5/5 | 0 |
| [ ] | [Warwick](#warwick-warwick) | `Warwick` | Needs fixes | Not started | 1/5 | 6 |
| [ ] | [Wukong](#wukong-monkeyking) | `MonkeyKing` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 2 |
| [ ] | [Xerath](#xerath-xerath) | `Xerath` | Major gaps / critical bugs | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Xin Zhao](#xin-zhao-xinzhao) | `XinZhao` | Solid baseline | Not started | 1/5 | 4 |
| [ ] | [Yasuo](#yasuo-yasuo) | `Yasuo` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 4 |
| [ ] | [Yorick](#yorick-yorick) | `Yorick` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 0 |
| [ ] | [Zac](#zac-zac) | `Zac` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Zed](#zed-zed) | `Zed` | Needs fixes | On sandbox, awaiting play-test | 5/5 | 1 |
| [ ] | [Ziggs](#ziggs-ziggs) | `Ziggs` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |
| [ ] | [Zilean](#zilean-zilean) | `Zilean` | Solid baseline | Not started | 3/5 | 4 |
| [ ] | [Zyra](#zyra-zyra) | `Zyra` | Unimplemented (Group 8) | Out of scope (disabled) | 0/5 | 5 |

---

## Per-Champion Audit & Checklist (Alphabetical, All 122)

### [ ] Aatrox (`Aatrox`)

- **Files:** 2 files, ~920 lines (`Characters/Aatrox`)
- **Overview:** Patch 4.20 Blood Well, Q dash/knockup, W toggle/3rd-hit proc, E converging blades, and R attack-range/AS buff are genuinely implemented using `ConditionalWeakTable` (clean per-unit state). Main issues are two deliberate modern/custom behaviors in R, unconditional CC clearing on Q knockup deactivate, and missing ward guard on W.
- **Status:** Solid baseline (minor bugs & custom deviations)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 8).** Tested headless; no separate review. Commits: `1e3c93b1`.
  - Play-test: (1) Die with the passive ready and walk: smooth movement with the running animation, through minions, until he is back; (2) While reviving nothing can target or hurt him, and he cannot attack or cast; (3) R on Sivir with her shield up: no damage.
- [x] **Passive — Blood Well (`AatroxPassive` / `CharScriptAatrox.cs`):** Stores self-paid HP costs, decays 2%/s after 5s, grants 30–55% max AS scaled by fill, and revives over 3s (225s flat CD, `CharScriptAatrox.cs:26-44, 250-290`). Note: `OnTakeDamage` checks `CurrentHealth <= 0 && source != INTERNALRAW` (`CharScriptAatrox.cs:270-273`), and `AatroxPassiveDeath` applies progress in discrete 0.5s steps (`CharScriptAatrox.cs:397-417`).
- [ ] **Q — Dark Flight (`AatroxQ`):** 70–250 (+0.6 bonus AD), 10% current HP cost, 285 damage radius, 150 knockup radius for 1s (`AatroxSpells.cs:12-98`). **Bug:** `AatroxQKnockup.OnDeactivate` unconditionally sets `SetCanAttack/Cast/Move(true)` (`AatroxSpells.cs:401-406`), which can prematurely clear overlapping CC.
- [ ] **W — Blood Thirst / Blood Price (`AatroxW` / `AatroxW2`):** Heal 20–40 (+0.25 bonus AD, tripled below 50% HP) / damage 60–200 (+1.0 bonus AD) with HP cost 15–50 (+0.25 bonus AD) in `CharScriptAatrox.cs:294-339`. **Bug:** `OnHitUnit` skips `BaseTurret`/`ObjBuilding` (`CharScriptAatrox.cs:316`) but is **missing an `IsWard` guard** (procs/stacks on wards). `Toggle` delays `SetSpell(nextSpell, 1, true, networkOld: true)` by `0.05s` (`AatroxSpells.cs:115-123`) — verify `AatroxW2.ini` exists in client data.
- [x] **E — Blades of Torment (`AatroxE`):** 75–215 (+0.6 bonus AD + 0.6 AP via `spellDamageRatio: 0.6f`), 40% slow for 1.75–2.75s, 5% current HP cost, shared `EHits` set across 3 missiles (`AatroxSpells.cs:139-214`). Matches 4.20.
- [x] **R — Massacre (`AatroxR`):** 200–400 (+1.0 AP) magic damage to enemy champions in 550 radius, +40/50/60% AS and +175 range for 12s (`AatroxSpells.cs:217-263`). **Custom deviations (non-4.20):** fears all non-epic minions/monsters/enemy pets for 3s (`AatroxSpells.cs:240-258`) and adds `SizeBonus = 0.25f` visual growth (`AatroxSpells.cs:378`).
- **Extras / Cross-Cutting:** Uses `Aatrox_{skin}_*.troy` template strings (flagged by `cold_audit.json` as 16 unresolved template literals — verify skin-substituted `.troy`s exist for `Base`/`Skin01`/`Skin02`). `TraceQ` debug logging was removed in `172471eb`. `CanFear` allocates a `string[]` per minion on R cast (`AatroxSpells.cs:260-262`). No `CBProject-Converted` fallbacks.
- **Pending To-Do:**
  - [ ] Add `IsWard` guard in `CharScriptAatrox.OnHitUnit` (`CharScriptAatrox.cs:316`).
  - [ ] Avoid unconditional `SetCanAttack/Cast/Move(true)` in `AatroxQKnockup.OnDeactivate` (`AatroxSpells.cs:401-406`).
  - [ ] Decide whether to keep or remove non-4.20 R minion fear (`AatroxSpells.cs:240-258`) and visual growth (`AatroxSpells.cs:378`).
  - [ ] Verify `AatroxW2` slot swap (`AatroxSpells.cs:121`) and `{skin}` `.troy` resolution in game client.

---

### [ ] Ahri (`Ahri`)

- **Files:** 1 file, ~834 lines (`Characters/Ahri/AhriSpells.cs`)
- **Overview:** Patch 4.20 kit including Charm +20% damage amplification and Essence Theft heal is implemented, **but** Q return-on-death is completely broken (null `TargetUnit` on `SpellTargetMissile`), static dictionaries leak/overwrite overlapping casts, Charm double-slows via `Move` speed, and Fox-Fire lacks orbiting visuals and uses a shortened range.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `5f618d0b`, `a3c1cd7f`.
  - Play-test: (1) R three times in a row; (2) E an enemy: they walk to you and stop when it ends; (3) Q: damage on the way out and back.
  - Check in the game client: Charm walk; orb return to corpse after death.
  - Audit claims below that testing or code reading disproved: AhriOrbReturnDead does not fail with null TargetUnit (TargettingType=7 line missile); it flew but dealt no pierce damage.
- [x] **Passive — Essence Theft (`AhriPassive` / `AhriKit`):** Gains up to 3 stacks/spell, heals `2 + level + 0.09 AP` per hit at 9 stacks (`AhriSpells.cs:42-81`). **Bugs:** missing `IsWard` guard in `OnSpellHitTarget` (`AhriSpells.cs:50`); `BeginSpellCast` consumes `AhriSoulCrusher` on W cast even if 0 fox-fires ever hit (`AhriSpells.cs:339`).
- [x] **Q — Orb of Deception (`AhriOrbofDeception`):** 40–140 (+0.35 AP) magic out / true back (`AhriSpells.cs:135-322`). **Bugs:** (1) **`AhriOrbReturnDead` is broken** — `OnMissileEnd` calls `SpellCast(owner, default, corpsePos, ...)` (`AhriSpells.cs:215`), spawning a `SpellTargetMissile` (`TargettingType=1`, `LineMissileTrackUnits=1`) with null `TargetUnit`, which logs `"TargetUnit can't be null!"` and immediately removes itself (`SpellTargetMissile.cs:39-44`); it also lacks `OnMissileUpdate` AoE hits. (2) Recasting Q overwrites `OrbOutContext[NetId]` / `OrbReturnContext[NetId]` (`AhriSpells.cs:149-155`).
- [x] **W — Fox-Fire (`AhriFoxFire`):** 3 homing bolts, 40–140 (+0.4 AP), 30% repeat hit (`AhriSpells.cs:325-398, 619-677`). **Bugs:** scan range is hardcoded `550f` (`AhriSpells.cs:660`) vs `AhriFoxFire.ini` `CastRange=750` / `AhriFoxFireMissileTwo.ini` `725`; `AhriFoxFireMissile` (ExtraSpell3) is an empty stub with no orbiting flame visuals; missing `IsWard` guard.
- [x] **E — Charm (`AhriSeduce`):** 60–180 (+0.35 AP), 1–2s charm, +20% damage amp for 6s (`AhriSpells.cs:401-462, 680-750`). **Bugs:** `AhriSeduce.OnDeactivate` unconditionally calls `SetCanAttack/Cast(true)` (`AhriSpells.cs:707-708`); `WalkTowardCaster` passes `GetMovementSpeed(owner) * 0.5f` to `Move(...)` while `OnUpdateStats` already applies `-0.5f` MS mod (**double-slows**, `AhriSpells.cs:718, 731`); missing `IsWard` / stealth visibility guard in `AhriSeduceMissile.TargetExecute` (`AhriSpells.cs:432`).
- [x] **R — Spirit Rush (`AhriTumble`):** 3 dashes in 10s, 3 bolts/dash, 70–150 (+0.3 AP), free recast mana (`AhriSpells.cs:465-545, 752-821`). Scan range is `600f` (`AhriSpells.cs:531`) vs `AhriTumbleMissile.ini` `CastRange=800`. Missing `IsWard` guard.
- **Extras / Cross-Cutting:** **5 static mutable dictionaries** (`AhriSpells.cs:30-34`: `OrbOutContext`, `OrbReturnContext`, `FoxFireContext`, `SeduceContext`, `TumbleContext`) keyed by `NetId` — never cleaned up on death/disconnect/end-of-cast, and overwritten on overlapping casts. Legacy `CBProject-Converted/Characters/Ahri/Scripts/CharScriptAhri.cs` still exists.
- **Pending To-Do:**
  - [x] Fix `AhriOrbReturnDead` so returning Q works after Ahri dies (`AhriSpells.cs:212-217, 297-318`).
  - [ ] Replace 5 static `Dictionary<uint, CastContext>` with per-cast/instance state or `ConditionalWeakTable` (`AhriSpells.cs:30-34`).
  - [x] Fix Charm double-slow (`AhriSpells.cs:718, 731`) and unconditional CC clear (`AhriSpells.cs:707-708`).
  - [ ] Align W/R target scan ranges with `.ini` (`550`->`725/750`, `600`->`800`), add W orbiting visuals, and add `IsWard` guards across Q/W/E/R/passive.

---

### [ ] Akali (`Akali`)

- **Files:** 1 file, ~588 lines (`Characters/Akali/AkaliSpells.cs`)
- **Overview:** Patch 4.20 Twin Disciplines, Mark of the Assassin, Twilight Shroud, Crescent Slash (procs Q mark), and buff-based Shadow Dance charges are implemented and match `.ini` values. Notable bugs: shroud dies with Akali, R skips spell shields (`DoesntBreakShields = true`), R timer ignores death/interruption, and missing building/ward guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `f70a82ee`, `c0ab3f25`.
  - Still open: E uses the current Q rank and AP for the mark, not those of the throw; 4.20 rule not confirmed.
  - Play-test: (1) Press R and then E or Q at once: the dash must finish and both damages must land; (2) Look at the R dash animation and trail; (3) Press R and click away while flying: she must walk away and not attack.
  - Check in the game client: shroud visuals after Akali dies; R dash animation.
  - Audit claims below that testing or code reading disproved: DoesntBreakShields is not read by the engine; W cast beyond 700 is walked into range by the engine, no clamp needed; W stealth OnDeactivate clobbering: fixed in engine already.
- [x] **Passive — Twin Disciplines (`AkaliTwinDisciplines`):** Bonus magic on-hit `6% + AP/600` and spell vamp `6% + bonusAD/600` (`AkaliSpells.cs:422-503`; `GetFlatPhysicalDamageMod` verified = bonus AD). **Bug:** `AkaliTwinAp.OnHitUnit` skips `BaseTurret` (`AkaliSpells.cs:482`) but is **missing `ObjBuilding` and `IsWard` guards**.
- [x] **Q — Mark of the Assassin (`AkaliMota`):** 35–115 (+0.4 AP) throw, 45–145 (+0.5 AP) proc + 20–40 energy (`AkaliSpells.cs:38-58, 179-227`). Missing `IsWard` guard on mark proc. Minor: E procs using current `owner.Spells.Q.Level` instead of the mark's stored damage (`AkaliSpells.cs:107-112`).
- [x] **W — Twilight Shroud (`AkaliSmokeBomb`):** 8s shroud, decaying 20–100% MS burst, 14–30% slow, team vision bubble (`AkaliSpells.cs:61-78, 232-360`). **Bugs:** (1) `Buffs.AkaliSmokeBomb` is placed on Akali with `PersistsThroughDeath = false`, so **shroud disappears instantly if Akali dies**; (2) `AkaliSmokeBomb.SelfExecute` doesn't clamp cast position to `700f` (`AkaliSpells.cs:71`); (3) `AkaliWStealth.OnDeactivate` unconditionally calls `SetGhosted(false)` / `SetStealthed(false)` (`AkaliSpells.cs:316-317`), overwriting external stealth/ghost; (4) missing `IsWard` guard on slow AoE (`AkaliSpells.cs:286`).
- [x] **E — Crescent Slash (`AkaliShadowSwipe`):** 30–130 (+0.6 total AD + 0.3 AP) physical, triggers Q mark (`AkaliSpells.cs:81-114`). Matches Patch 4.20 `.ini`.
- [x] **R — Shadow Dance (`AkaliShadowDance`):** 100–250 (+0.5 AP), up to 3 charges, 30/22.5/15s recharge scaled by CDR (`AkaliSpells.cs:17-22, 117-174`; `GetPercentCooldownMod` verified negative so `1 + mod = 1 - cdr`). **Bugs:** (1) `MetaData.DoesntBreakShields = true` (`AkaliSpells.cs:122`) prevents R from breaking/being blocked by spell shields; (2) delayed damage timer (`AkaliSpells.cs:154-160`) only checks `!victim.Stats.IsDead` (deals damage even if Akali died or was interrupted mid-dash).
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Akali/Scripts/CharScriptAkali.cs` still exists. Verify `GrantOpeningCharges` (`AkaliSpells.cs:544-557`) grants the intended starting charges on leveling R at 6 (currently 2 charges + timer).
- **Pending To-Do:**
  - [x] Move Twilight Shroud buff to a ground marker/zone so it persists if Akali dies, and clamp W cast range to `700f` (`AkaliSpells.cs:71, 232-298`).
  - [x] Set `DoesntBreakShields = false` on `AkaliShadowDance` and check Akali alive/uninterrupted on dash arrival (`AkaliSpells.cs:122, 154-160`).
  - [x] Add `ObjBuilding`/`IsWard` guards in `AkaliTwinAp.OnHitUnit` (`AkaliSpells.cs:482`) and `IsWard` guards on Q/W.
  - [x] Avoid overwriting external ghost/stealth in `AkaliWStealth.OnDeactivate` (`AkaliSpells.cs:316-317`).

---

### [ ] Alistar (`Alistar`)

- **Files:** 1 file, ~400 lines (`Characters/Alistar/AlistarSpells.cs`)
- **Overview:** Patch 4.20 Q/W/E/R/Trample numbers match `.ini` data closely (`PhysicalReduction`/`MagicalReduction` verified working in `AttackableUnit.cs:890-914`). Main real bugs: E cooldown reduction only triggers on Alistar's own kills/assists (not any nearby enemy death), Headbutt+Pulverize combo breaks because Headbutt dashes to stale cast pos and overwrites Q knockup, and CC deactivation resets flags unconditionally.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `6c486b39`, `524db385`.
  - Play-test: (1) W then Q quickly and slowly: both must hit every time; (2) Press E while charging: the headbutt must still land.
  - Check in the game client: Headbutt-Pulverize combo timing and animations; Headbutt re-aim when target blinks.
  - Audit claims below that testing or code reading disproved: CC flag clobbering (already fixed in engine).
- [x] **Passive — Trample (`ColossalStrength` / `AlistarTrample`):** `7 + (level-1) + 0.1 AP` magic DPS for 3s on spell cast, 2x to non-champion/non-turret units (`AlistarSpells.cs:268-347`). **Bugs:** missing `IsWard` guard (doubles damage onto wards); `AlistarTrample.OnDeactivate` unconditionally calls `SetGhosted(false)` (`AlistarSpells.cs:295`).
- [x] **Q — Pulverize (`Pulverize`):** 60–130? Wait — `Effect2Amount` = 60–240 (+0.5 AP), 365 radius, 1s knockup + 0.5s stun (`AlistarSpells.cs:11-36, 118-152`). **Bugs:** `OnDeactivate` unconditionally calls `SetCanAttack/Cast/Move(true)` AND `ApplyStun(attacker, owner, 0.5f)` even when cleansed/removed early (`!expired`, `AlistarSpells.cs:139-144`); missing `IsWard` guard.
- [x] **W — Headbutt (`Headbutt`):** 55–275 (+0.7 AP), 650 knockback (`AlistarSpells.cs:39-60, 154-239`). **Bugs:** (1) dashes to target's cast-time position and silently drops damage/CC if target moves >400f away (`AlistarSpells.cs:56, 187`); (2) WQ combo broken because `Headbutt.Resolve` applies `HeadbuttTarget` knockback even if target was just Pulverized (`AlistarSpells.cs:196`); (3) `HeadbuttTarget.OnDeactivate` unconditionally resets `SetCanAttack/Cast/Move(true)` (`AlistarSpells.cs:225-231`).
- [x] **E — Triumphant Roar (`TriumphantRoar`):** 60–180 (+0.2 AP) self heal, 50% to nearby allies (`AlistarSpells.cs:62-84`). **Major Patch 4.20 bug:** `CharScriptAlistar.RefundTriumphantRoar` (`AlistarSpells.cs:364-391`) only hooks `OnKill` and `OnAssist` instead of **any enemy unit dying within 575 range**.
- [x] **R — Unbreakable Will (`FerociousHowl`):** Cleanses CC, 70% physical/magic DR, +60/75/90 AD for 7s (`AlistarSpells.cs:86-113, 241-265`). Matches Patch 4.20 `.ini`.
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Alistar/Scripts/CharScriptAlistar.cs` still exists.
- **Pending To-Do:**
  - [x] Fix Triumphant Roar CD refund to trigger on any nearby enemy unit death within 575 range (`AlistarSpells.cs:364-391`).
  - [x] Fix `Pulverize.OnDeactivate` (`!expired` guard on post-knockup stun, avoid unconditional CC flag reset, `AlistarSpells.cs:139-144`) and `HeadbuttTarget.OnDeactivate` (`AlistarSpells.cs:225-231`).
  - [x] Fix Headbutt chasing/WQ combo interaction (`AlistarSpells.cs:56, 187, 196`).
  - [x] Add `IsWard` guard in `Pulverize` and `AlistarTrample` and avoid overwriting external ghost.

---

### [ ] Amumu (`Amumu`)

- **Files:** 1 file, ~403 lines (`Characters/Amumu/AmumuSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match `.ini` data closely (`GetMaxHealth` ignores unused `PARType` arg, `IncFlatPhysicalReduction` verified working in `AttackableUnit.cs:914`). Real bugs: Tantrum CD refund procs on ALL damage sources instead of basic attacks only, Bandage Toss `CanCast` omits `GetCanCast`, Despair gives a free initial tick, and missing ward guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `ab2df86b`.
  - Still open: Two Amumus stack Cursed Touch on one target; 4.20 rule not confirmed.
  - Play-test: (1) Hit a champion with Q and press R while flying: he must arrive and the R must hit; (2) Switch W on and off: only switching on and each second cost mana; (3) Throw Q over a ward at a champion.
  - Check in the game client: Q beam and dash animation.
  - Audit claims below that testing or code reading disproved: Tantrum refund and Cursed Touch: engine raises OnBeingHit/OnHitUnit only for attacks (spell hit gave no refund); BandageToss CanCast: silenced cast is refused by the engine; Despair free tick: activation is charged mana by the cast; ward guards: wards take 0 spell damage; R SetCanMove clobbering fixed in engine; DoesntBreakShields is not read by the engine.
- [x] **Passive — Cursed Touch (`CursedTouchMarker` / `CursedTouch`):** -15/-20/-25 MR at levels 1/7/13 for 3s (`AmumuSpells.cs:167-205, 369-388`). **Bug:** `OnHitUnit` lacks `damageSource == DAMAGE_SOURCE_ATTACK` and `IsWard` guards (`AmumuSpells.cs:378-387`).
- [x] **Q — Bandage Toss (`BandageToss` / `SadMummyBandageToss`):** 80–280 (+0.7 AP), 1100 range, 1s stun (`AmumuSpells.cs:10-80, 207-244`). **Bugs:** `CanCast()` checks only `GetCanMove(owner)` and **misses `GetCanCast(owner)`** (`AmumuSpells.cs:22-25, 48-51`); casts `(ObjAIBase)target` unchecked (`AmumuSpells.cs:69`); missing `IsWard` guard (relies on `.ini` flags).
- [x] **W — Despair (`AuraofDespair`):** 8–24 + (1–3% + 0.01/AP) max HP/s, 8 mana/s (`AmumuSpells.cs:82-104, 246-297`). **Bugs:** `OnActivate` fires a free damage tick without checking/draining mana (`AmumuSpells.cs:256-259`); missing `IsWard` guard (`AmumuSpells.cs:289`). Misleading `PrimaryAbilityResourceType.MANA` passed to `GetMaxHealth`.
- [x] **E — Tantrum (`Tantrum`):** 75–175 (+0.5 AP), 2–10 flat physical DR (`AmumuSpells.cs:106-132, 299-332`). **Bug:** `Buffs.Tantrum.OnBeingHit` (`AmumuSpells.cs:319-329`) reduces E CD by 0.5s on **any damage hit (spells, DoTs, turrets)** instead of basic attacks only (`damageSource != DAMAGE_SOURCE_ATTACK`).
- [x] **R — Curse of the Sad Mummy (`CurseoftheSadMummy`):** 150–350 (+0.8 AP), 550 radius, 2s root+disarm (`AmumuSpells.cs:134-162, 334-362`). **Bug:** `OnDeactivate` unconditionally calls `SetCanMove/Attack(true)` (`AmumuSpells.cs:349-353`). Missing `IsWard` guard.
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Amumu/Scripts/CharScriptAmumu.cs` still exists.
- **Pending To-Do:**
  - [x] Gate `Buffs.Tantrum.OnBeingHit` CD reduction to `DamageSource.DAMAGE_SOURCE_ATTACK` (`AmumuSpells.cs:319-329`).
  - [x] Add `GetCanCast(owner)` to `BandageToss.CanCast()` and `SadMummyBandageToss.CanCast()` (`AmumuSpells.cs:22-25, 48-51`).
  - [x] Add `IsWard` guards across passive/Q/W/E/R and `DAMAGE_SOURCE_ATTACK` guard in `CharScriptAmumu.OnHitUnit`.
  - [x] Avoid unconditional `SetCanMove/Attack(true)` in `CurseoftheSadMummy.OnDeactivate` (`AmumuSpells.cs:349-353`).

---

### [ ] Anivia (`Anivia`)

- **Files:** 1 file, ~767 lines (`Characters/Anivia/AniviaSpells.cs`)
- **Overview:** Full Patch 4.20 kit numbers match `.ini` data. **However**, both Q and R recast UX rely on `SetTargetingType(...)`, which is verified to be an **empty stub** in `GameServerLib` (`Functions.cs:1280`), plus Q detonation lacks building/ward guards, W sets `SetNoRender(true)` on ice blocks, and egg/Q stun clear CC flags unconditionally.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `f1c4177d`, `3cdf8d8c`.
  - Still open: Visibility of the ice wall needs the client.
  - Play-test: (1) Passive: die twice within 60 s: egg first, real death second; the egg is ready again 60 s after she hatches; (2) W: the ice wall is visible and blocks the way; (3) R: press again to stop; a silence stops it too.
- [x] **Passive — Rebirth (`RebirthReady` / `Rebirth` / `RebirthCooldown`):** Egg form for 6s with -40/-25/-10/+5/+20 armor/MR, 240s CD (`AniviaSpells.cs:19-31, 306-440`). `Rebirth.OnDeactivate` unconditionally calls `SetCanAttack/Cast/Move(true)` and `PopAllCharacterData(owner)` (`AniviaSpells.cs:397-401`).
- [x] **Q — Flash Frost (`FlashFrost`):** 60–180 (+0.5 AP) pass-through + detonation, 20% slow, 1s stun (`AniviaSpells.cs:63-130, 463-556`). **Bugs:** (1) `SetTargetingType` recast switch is an **empty stub** (`AniviaSpells.cs:484, 520`, `Functions.cs:1280`); (2) `Detonate` is **missing building and `IsWard` guards** (`AniviaSpells.cs:546-553`) unlike `FlashFrostSpell.TargetExecute`; (3) recasting before `OnLaunchMissile` skips detonation and puts Q on full CD (`AniviaSpells.cs:518-534`).
- [x] **W — Crystallize (`Crystallize`):** 4–8 segments (400–800 wide) for 5s, pushes nearby units out (`AniviaSpells.cs:134-179, 559-626`). **Verify:** `Crystallize.OnActivate` sets `SetNoRender(owner, true)` (`AniviaSpells.cs:569`) — check if wall model is invisible in client.
- [x] **E — Frostbite (`Frostbite`):** 55–175 (+0.5 AP), 2x vs Chilled (`AniviaSpells.cs:183-209`). Clean, matches Patch 4.20.
- [x] **R — Glacial Storm (`GlacialStorm`):** 80–160 (+0.25 AP) DPS, 40–60 mana/s, 20% MS/AS slow, cancels if silenced/out of mana/>=1200 range (`AniviaSpells.cs:213-253, 643-747`). **Bugs:** `SetTargetingType` is an **empty stub** (`AniviaSpells.cs:666, 682`); missing `IsWard` guard; redundant Chilled buff re-add every `0.25s` and `0.5s` (`AniviaSpells.cs:701-743`).
- **Extras / Cross-Cutting:** Uses `ConditionalWeakTable` for orb tracking (clean). Legacy `CBProject-Converted/Characters/Anivia/Scripts/CharScriptAnivia.cs` still exists.
- **Pending To-Do:**
  - [x] Fix/implement `SetTargetingType` in engine or use `SetSpell` swap for Q/R recast (`AniviaSpells.cs:484, 520, 666, 682`, `Functions.cs:1280`).
  - [x] Add building and `IsWard` guards to `FlashFrost.Detonate` (`AniviaSpells.cs:546-553`) and `IsWard` guard to `GlacialStorm`.
  - [x] Guard instant Q recast before `OnLaunchMissile` (`AniviaSpells.cs:518-534`).
  - [ ] Verify W ice wall visibility with `SetNoRender(owner, true)` in game client (`AniviaSpells.cs:569`).

---

### [ ] Annie (`Annie`)

- **Files:** 7 files, ~532 lines (`Characters/Annie`)
- **Overview:** Numbers were corrected vs `CBProject-Converted` to match Patch 4.20 `.ini` values, **but there are three severe bugs**: (1) **`InfernalGuardianBurning.OnUpdateStats` calls `IncMaxHealth(..., true)` every stat tick**, regenerating rank 2/3 Tibbers by +900/+1800 HP continuously; (2) **Q/W/R stun-consuming casts immediately grant 1 Pyromania stack**, reducing subsequent stun cadence from 4 spells to 3; (3) **Tibbers basic attacks still fall back to `CBProject-Converted/Spells/AnnieTibbersBasicAttack.cs`** (wrong damage type/source and breaks with duplicate Annies).
- **Status:** Has major gaps (critical Tibbers HP regen + passive cadence bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `31833e08`, `77153010`, `e568400e`.
  - Still open: Tibbers dies with Annie: left as it was, not checked against 4.20.
  - Play-test: (1) Cast 4 spells, then Q, W or R: it stuns, and the counter starts again from zero; (2) Summon Tibbers: he loses health when hit and does not heal back to full; (3) Press R again to send Tibbers to another target.
  - Check in the game client: Tibbers health bar and attack animation; stun-ready particle.
  - Audit claims below that testing or code reading disproved: charVars.SpellWillStun sharing between W and R caused no observed fault (casts are sequential); replaced anyway as roadmap asked.
- [x] **Passive — Pyromania (`AnniePassive.cs`, `CharScriptAnnie.cs`):** Level-scaled stun 1.25/1.50/1.75s (1–5/6–10/11–18), 4 stacks (`BuffManager.AddStack` verified to invoke `OnActivate` on stack 4). **Bug:** `AnnieQ.cs:35`, `AnnieW.cs:31`, and `AnnieR.cs:78` unconditionally add a `Pyromania` stack even on the cast that **consumes** `Pyromania_particle` (real Patch 4.20 leaves Annie at 0 stacks).
- [x] **Q — Disintegrate (`AnnieQ.cs`):** 80–220 (+0.8 AP), mana + 50% CD refund on kill (`AnnieQ.cs:20-80`). Grants stack on stun-consuming hit (bug above). Consumes stun on hit rather than cast (note: verify vs W/R race).
- [x] **W — Incinerate (`AnnieW.cs`):** 70–250 (+0.85 AP) (`AnnieW.cs:20-52`). Uses shared `charVars.SpellWillStun` (`AnnieW.cs:24-37`) and grants stack on stun-consuming cast.
- [x] **E — Molten Shield (`AnnieE.cs`):** 20–60 armor/MR, 20–60 (+0.2 AP) reflect vs basic attacks, 5s (`AnnieE.cs:18-67`). Correctly checks `Pyromania_particle == 0` before adding stack.
- [x] **R — Summon: Tibbers (`AnnieR.cs`, `AnnieRBuffs.cs`):** 175–425 (+0.8 AP) burst, 35 (+0.2 AP)/s burn, 45s duration, `SetSpell` swap to `InfernalGuardianGuide` (`AnnieR.cs:29-138`, `AnnieRBuffs.cs:25-87`). **Critical bugs:** (1) `InfernalGuardianBurning.OnUpdateStats` calls `IncMaxHealth(owner, healthAmount, true)` (`AnnieRBuffs.cs:71`) — verified `Stats.CurrentHealth` setter writes `_oldStat.HP` (`Stats.cs:49-53`), so `RestoreStatState()` preserves **+900/+1800 current HP added on EVERY stat update tick**! (2) `SpawnPet` ignores its `healthBonus`/`damageBonus` params (`//TODO` in `Functions.BBB.cs:21-22`). (3) Uses shared `charVars.SpellWillStun` (`AnnieR.cs:72-86`). (4) `AnnieTibbersBasicAttack` falls back to `CBProject-Converted`, dealing `DAMAGE_TYPE_MAGICAL` / `DAMAGE_SOURCE_PROC` instead of physical attack damage and using `GetChampionBySkinName("Annie", teamID)` (breaks with duplicate Annies).
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Annie/Scripts/CharScriptAnnie.cs` still exists. `InfernalGuardianGuide.ini` exists for the R recast swap.
- **Pending To-Do:**
  - [x] **CRITICAL:** Fix `InfernalGuardianBurning.OnUpdateStats` so `IncMaxHealth(owner, healthAmount, false)` is used (or apply initial current HP bonus once in `OnActivate`) (`AnnieRBuffs.cs:71`).
  - [x] Do not grant a `Pyromania` stack on stun-consuming casts in `AnnieQ.cs:35`, `AnnieW.cs:31`, `AnnieR.cs:78`.
  - [x] Port `AnnieTibbersBasicAttack.cs` into `Chronobreak-Scripts/Characters/Annie/` using `DAMAGE_TYPE_PHYSICAL` / `DAMAGE_SOURCE_ATTACK` and the pet's owner instead of `GetChampionBySkinName`.
  - [x] Replace shared `charVars.SpellWillStun` with per-cast flag in `AnnieW.cs` and `AnnieR.cs`.

---

### [ ] Ashe (`Ashe`)

- **Files:** 1 file, ~512 lines (`Characters/Ashe/AsheSpells.cs`)
- **Overview:** Patch 4.20 Focus/Q/W/E/R structure is implemented, **but has a severe damage bug on Q**: `FrostArrow` passes `GetTotalAttackDamage(owner)` **and** `physicalDamageRatio: 1` to `ApplyDamage`, **double-counting all Bonus AD** on every Frost Shot basic attack. Also has a static hit-set dictionary leak and wastes Focus on non-crittable targets.
- **Status:** Has major gaps (Q double-AD bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `94cbe27b`, `e568400e`.
  - Still open: A Frost Shot fired with too little mana still slows once.
  - Play-test: (1) Toggle Q and attack: targets are slowed and mana drops per attack; (2) Volley into a group: each enemy is hit once; (3) Long-range R: longer stun the farther it flies.
  - Check in the game client: Volley wind-up and arrows; Hawkshot reveal and range clamp.
  - Audit claims below that testing or code reading disproved: Volley arrows are not 1000 long: they travel 1200 (ini CastRange); shared VolleyHits / instance fields cause no observable fault at these cooldowns; Volley and Arrow wind-ups already play (0.25s).
- [x] **Passive — Focus (`Focus` / `AsheCritChanceReady`):** 4–8 stacks/s after 3s without attacking (`AsheSpells.cs:256-318`). **Bug:** `AsheCritChanceReady.OnHitUnit` consumes the guaranteed crit on **any** attack hit (including turrets/inhibitors/wards that cannot crit, `AsheSpells.cs:309-317`).
- [x] **Q — Frost Shot (`FrostShot` / `FrostArrow`):** Toggle, 15–35% slow for 2s, 8 mana/attack (`AsheSpells.cs:30-75, 320-366`). **CRITICAL BUG:** `FrostArrow.TargetExecute` (`AsheSpells.cs:64-65`) passes `GetTotalAttackDamage(owner)` with `physicalDamageRatio: 1`, which in `ApplyDamage` (`Functions.cs:587-592`) adds `AttackDamage.TotalBonus * 1` **a second time** (`Base AD + 2x Bonus AD` per auto!). Missing `ObjBuilding`/`IsWard` guards on slow (`AsheSpells.cs:67`).
- [x] **W — Volley (`Volley` / `VolleyAttack`):** 7 arrows, 40–80 (+1.0 total AD), applies Frost Shot (`AsheSpells.cs:77-151`). Uses `1000f` arrow length vs `VolleyAttack.ini` `CastRange=1200`. Missing `ObjBuilding`/`IsWard` guards on slow (`AsheSpells.cs:139`).
- [x] **E — Hawkshot (`AsheSpiritOfTheHawk`):** 2500–5500 clamped range, 1000 vision bubble for 5s, flat 3 bonus gold passive (`AsheSpells.cs:153-200, 368-385`). Instance field `clamped` breaks if overlapping casts occur.
- [x] **R — Enchanted Crystal Arrow (`EnchantedCrystalArrow`):** 250–600 (+1.0 AP), 50% splash in 400f, 50% slow 3s, 1–3.5s stun (`AsheSpells.cs:202-251`). Instance field `spent` / `charVars.CastPoint` overwrite on overlapping casts; `OnDeactivate` unconditionally resets `SetCanAttack/Cast/Move(true)` (`AsheSpells.cs:413-418`); missing `IsWard` guard in splash.
- **Extras / Cross-Cutting:** **Static mutable dictionary** `VolleyHits` (`AsheSpells.cs:15`) never cleaned up and overwritten on overlapping W casts. Legacy `CBProject-Converted/Characters/Ashe/Scripts/CharScriptAshe.cs` still exists.
- **Pending To-Do:**
  - [x] **CRITICAL:** Change `physicalDamageRatio` from `1` to `0` in `FrostArrow.TargetExecute` (`AsheSpells.cs:64-65`).
  - [x] Prevent `AsheCritChanceReady` from being consumed on structures/wards (`AsheSpells.cs:309-317`).
  - [x] Replace static `VolleyHits` dictionary with `ConditionalWeakTable` / per-cast state (`AsheSpells.cs:15`).
  - [x] Align Volley arrow length (`1000f` vs `1200f`), add `ObjBuilding`/`IsWard` guards, and fix unconditional CC clear in R stun (`AsheSpells.cs:413-418`).

---

### [ ] Azir (`Azir`)

- **Files:** 8 files, ~1,334 lines (`Characters/Azir`)
- **Overview:** Surprisingly complete Patch 4.20 kit (Will of the Emperor, Disc of the Sun, W ammo + turret cast, Q marching slow stacks, E dash/knockup/shield, R charging/standing wall). Main gaps/risks: static `States` dict leak, W auto-spends soldiers within 300f of an enemy turret, Sun Disc raises instantly without channeling (`Turret.lua` unverified), `AzirSoldierBasicAttack.cs` is an empty stub, and unconditional CC clears / missing ward guards.
- **Status:** Solid baseline (needs fixes & runtime verification)
- **Progress (2026-12-25): Started, not finished.** Only an uncommitted, untested first edit exists.
- [ ] **Passive — Shurima's Legacy (`AzirPassive` / `AzirTowerClick`):** `1.25% AS per 1% CDR` (`AzirSpells.cs:204-224`, matches 4.20). Disc of the Sun (`CharScriptAzir.cs:186-252`): **missing channel** (raises immediately on click) and spawns `AzirSunDisc` with `aiScript: "Turret.lua"` (needs runtime verification of aggro/targeting/beam).
- [ ] **W — Arise! (`AzirW`):** 2 charges, 12–8s recharge * (1 - CDR), soldier damage 50–180 (+0.6 AP, 25% extra soldier), turret damage `90 + 15*level + 0.6 AP` (`AzirW.cs:1-60`, `CharScriptAzir.cs:254-322`). **Bugs:** `TurretSummonRadius = 300f` (`AzirW.cs:45-55`) consumes a soldier to damage a turret when casting nearby even if unintended; missing `IsWard` guard on soldier cleave (`CharScriptAzir.cs:307`); `OnUpdateStats` range hack lags when `owner.TargetUnit` changes (`CharScriptAzir.cs:406-412`).
- [ ] **Q — Conquering Sands (`AzirQ`):** 75–195 (+0.5 AP), 25% stacking slow per soldier for 1s (`AzirSpells.cs:25-72`, `CharScriptAzir.cs:507-532`). Missing `IsWard` guard.
- [ ] **E — Shifting Sands (`AzirE`):** 60–180 (+0.4 AP), 0.5s knockup, shield 80–240 (+0.15 bonus HP) for 4s (`AzirSpells.cs:74-122`, `CharScriptAzir.cs:544-576`). `AzirEKnockup.OnDeactivate` unconditionally resets `SetCanAttack/Cast/Move(true)` (`AzirSpells.cs:307-312`); missing `IsWard` guard.
- [ ] **R — Emperor's Divide (`AzirR`):** 4–6 soldiers, 150–300 (+0.6 AP), 5–7s wall, 20% ally MS (`AzirSpells.cs:124-187`, `CharScriptAzir.cs:578-643`). **Bugs:** missing `IsWard` guard; standing wall push can be blinked/dashed cleanly across in a single frame without intersecting `WallHalfThickness`; `AzirRBump.OnDeactivate` unconditionally resets `SetCanAttack/Move(true)` (`AzirSpells.cs:357-361`).
- **Extras / Cross-Cutting:** **Static mutable dictionary** `States` (`CharScriptAzir.cs:116`) never cleaned up on disconnect/game end (unlike `ConditionalWeakTable`). `AzirSoldierBasicAttack.cs` is an empty 6-line stub. `AzirBasicAttack.cs` and `AzirBasicAttack2.cs` are duplicate files with magic `(FXFlags)416`. `AzirFunctions.cs` uses legacy namespace `ValkyrieScripts.Characters.Azir` and has commented-out enemy VFX.
- **Pending To-Do:**
  - [ ] Switch `Azir.Kit.States` from `Dictionary<uint, State>` to `ConditionalWeakTable` (`CharScriptAzir.cs:116`).
  - [ ] Add `IsWard` guards on soldier cleave, Q, E, and R wall hits.
  - [ ] Fix W turret-cast behavior so nearby placement doesn't accidentally consume a soldier (`AzirW.cs:45-55`).
  - [ ] Avoid unconditional CC resets in `AzirEKnockup.OnDeactivate` (`AzirSpells.cs:307-312`) and `AzirRBump.OnDeactivate` (`AzirSpells.cs:357-361`).
  - [ ] Verify Disc of the Sun (`Turret.lua`), Sun Disc HP decay (`IncHealth` negative), and R wall dash-blocking in-game; add missing enemy soldier VFX if needed.

---

### [ ] Blitzcrank (`Blitzcrank`)

- **Files:** 1 file, ~598 lines (`Characters/Blitzcrank/BlitzcrankSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match `.ini` data closely (Overdrive correctly has no self-slow in 4.20; Power Fist deals 2x total AD without double-dipping). Main bugs: unconditional CC resets on Q/E deactivate, missing ward guards on E/R, and misleading `PrimaryAbilityResourceType.MANA` passed to `GetHealth`/`GetMaxHealth`.
- **Status:** Solid baseline (minor bugs)
- **Progress (2026-12-25): Started, not finished.** Only an uncommitted, untested first edit exists.
- [x] **Passive — Mana Barrier (`ManaBarrierIcon` / `ManaBarrier`):** Triggers below 20% HP, 50% current mana shield for 10s, 90s CD (`BlitzcrankSpells.cs:156-267`). Minor: `OnPreDamage` spawns hit VFX even for `0` damage hits.
- [ ] **Q — Rocket Grab (`RocketGrab` / `RocketGrabMissile`):** 80–300 (+1.0 AP), 925 range, width 70, speed 1800 (`BlitzcrankSpells.cs:10-70, 269-329`). **Bug:** `RocketGrab2.OnDeactivate` unconditionally calls `SetCanAttack/Cast/Move(true)` (`BlitzcrankSpells.cs:313-317`).
- [x] **W — Overdrive (`Overdrive`):** +16–32% MS, +30–62% AS for 8s, Piltover Customs skin 4 custom VFX (`BlitzcrankSpells.cs:72-89, 331-389`). Matches Patch 4.20 `.ini`.
- [ ] **E — Power Fist (`PowerFist` / `PowerFistAttack`):** 2x total AD (`1x` in `PowerFistAttack.TargetExecute` + `+1x` in `Buffs.PowerFist.OnHitUnit`), 1s knockup, CD starts on consume/expiry (`BlitzcrankSpells.cs:91-125, 391-471`). **Bugs:** missing `IsWard` guard (knocks up wards, `BlitzcrankSpells.cs:430`); `PowerFistSlow.OnDeactivate` unconditionally calls `SetCanMove/Attack/Cast(true)` (`BlitzcrankSpells.cs:458-463`); `OnHitUnit` lacks `HIT_Dodge`/`HIT_Miss` guard.
- [ ] **R — Static Field (`StaticField`):** Active 250–500 (+1.0 AP), 600 radius, 0.5s silence; passive 100–300 (+0.2 AP) every 2.5s in 450 radius (`BlitzcrankSpells.cs:127-153, 473-522`). Missing `IsWard` guard on passive & active.
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Blitzcrank/Scripts/CharScriptBlitzcrank.cs` still exists.
- **Pending To-Do:**
  - [ ] Replace 4-arg `RemoveShield(owner, manaShield, true, true)` (`BlitzcrankSpells.cs:249`), which calls `SetShield(..., 0, true)` and wipes **all** physical+magical shields on Blitzcrank (`Functions.cs:2027-2034`).
  - [ ] Avoid unconditional CC resets in `RocketGrab2.OnDeactivate` (`BlitzcrankSpells.cs:313-317`) and `PowerFistSlow.OnDeactivate` (`BlitzcrankSpells.cs:458-463`).
  - [ ] Add `IsWard` guards to `Buffs.PowerFist.OnHitUnit` (`BlitzcrankSpells.cs:430`) and `StaticField` active/passive.
  - [ ] Guard `ManaBarrier.OnPreDamage` against `<= 0` damage and `PowerFist.OnHitUnit` against dodge/miss.

---

### [ ] Brand (`Brand`)

- **Files:** 1 file, ~458 lines (`Characters/Brand/BrandSpells.cs`)
- **Overview:** Patch 4.20 numbers and Blaze combo effects (Q stun, W +25%, E spread, R champion bounce priority) match `.ini` data. Main bugs: Blaze DoT loses its 4th tick (6% instead of 8% max HP), static `WildfireBounces` dictionary leaks/collides on overlapping R casts, and missing ward/building guards on E spread and R bounces.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `ec36ea27`.
  - Still open: Q broken by crowd control costs its mana and cooldown, like Ezreal Q and Anivia Q.
  - Play-test: (1) Q on a burning target stuns; (2) Burn: four ticks after one spell; (3) R: the fireball jumps between nearby enemies.
  - Check in the game client: Blaze mark fx; Q fireball passing a ward.
  - Audit claims below that testing or code reading disproved: no missing Targetable guard: area queries already skip untargetable units; Conflagration spread does not reach buildings.
- [x] **Passive — Blaze (`BrandAblaze`):** 2% max HP/s for 4s (`BrandSpells.cs:318-358`). **Bug:** uses `ExecutePeriodically(1f, ref tickTimer, false)` with `4f` duration (`BrandSpells.cs:348`), so the final tick at `t=4.0s` can be skipped on expiration (only dealing 6% instead of 8%).
- [x] **Q — Sear (`BrandBlaze` / `BrandBlazeMissile`):** 80–240 (+0.65 AP), 2s stun if Ablaze (`BrandSpells.cs:109-174`). Missing `IsWard` guard.
- [x] **W — Pillar of Flame (`BrandFissure`):** 0.625s delay, 240 radius, 75–255 (+0.6 AP), +25% vs Ablaze (`BrandSpells.cs:176-202, 360-430`). Uses `TestCube` dummy minion; missing `IsWard` guard.
- [x] **E — Conflagration (`BrandConflagration` / `BrandConflagrationMissile`):** 70–210 (+0.55 AP), 300 spread radius if Ablaze (`BrandSpells.cs:204-263`). **Bug:** `BrandConflagrationMissile.TargetExecute` lacks `IsBuilding` and `IsWard` guards (`BrandSpells.cs:245-262`).
- [x] **R — Pyroclasm (`BrandWildfire` / `BrandWildfireMissile`):** 150–350 (+0.5 AP), up to 5 hits, prioritizes champions when bouncing off Ablaze target (`BrandSpells.cs:46-98, 265-305`). **Bugs:** static `WildfireBounces` dictionary (`BrandSpells.cs:20`) never cleaned up and resets an in-flight ult if recast; `FindNextWildfireTarget` lacks `IsWard` and `StatusFlags.Targetable` guards (`BrandSpells.cs:73-96`).
- **Extras / Cross-Cutting:** `BrandScorchAttack` (ExtraSpell4) is an empty stub. Legacy `CBProject-Converted/Characters/Brand/Scripts/CharScriptBrand.cs` still exists.
- **Pending To-Do:**
  - [x] Fix `BrandAblaze` so all 4 ticks (8% max HP total) reliably apply before/on expiration (`BrandSpells.cs:348-357`).
  - [ ] Replace static `WildfireBounces` dictionary with per-cast state (`BrandSpells.cs:20`).
  - [x] Add `IsWard`/`StatusFlags.Targetable` guards in `FindNextWildfireTarget` (`BrandSpells.cs:73-96`) and `IsBuilding`/`IsWard` guards in `BrandConflagrationMissile` and Q/W.

---

### [ ] Braum (`Braum`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `201` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Braum/Spells/` · 5 `ExtraSpells` · 28 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Concussive Blows (`BraumMarkDamageTracker`):** Not implemented. Braum adds stacks of Concussive Blows to enemies with basic attacks or Winter's Bite. He and his allies continue to add stacks with basic attacks, at 4 stacks their target will be stunned.
- [ ] **Q — Winter's Bite (`BraumQ`):** Not implemented (CD `10/9/8/7/6`, Cost `55/60/65/70/75`, Range `200000`).
- [ ] **W — Stand Behind Me (`BraumW`):** Not implemented (CD `14/13/12/11/10`, Cost `50/55/60/65/70`, Range `650`).
- [ ] **E — Unbreakable (`BraumE`):** Not implemented (CD `18/16/14/12/10`, Cost `30/35/40/45/50`, Range `25000`).
- [ ] **R — Glacial Fissure (`BraumRWrapper`):** Not implemented (CD `9`, Cost `100/100/100`, Range `25000`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `BraumQMissile`, `BraumBasicAttackShieldOverride`, `BraumRMissile`, `BraumBasicAttackPassiveOverride`, `BraumBasicAttackTower`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Braum/Spells/`.
  - [ ] Implement `CharScriptBraum` + Passive (`Concussive Blows`).
  - [ ] Implement Q (`BraumQ`), W (`BraumW`), E (`BraumE`), and R (`BraumRWrapper`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Braum"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [x] Caitlyn (`Caitlyn`)

- **Files:** 1 file, ~697 lines (`Characters/Caitlyn/CaitlynSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match `.ini` data closely. **One major mechanical gap:** R (`CaitlynAceintheHoleMissile`) **cannot be intercepted/body-blocked by intervening enemy champions** despite the code comment claiming it is, because it uses `SpellTargetMissile` (`TargettingType=1`, `LineMissileTrackUnits=1`). Also: static `PeacemakerHitCount` leak, W DoT can skip its 3rd tick, and Headshot can be wasted on wards.
- **Status:** Has major gaps (R cannot be body-blocked)
- **Progress (2026-12-25): On `main`, play-tested.** Commits: `882fde28`.
  - Check in the game client: An intercepted R bullet disappears on the interceptor; R laser and target indicators; Headshot indicator.
  - Audit claims below that testing or code reading disproved: The trap DoT does deal all 3 ticks; The trap debuff's SetCanMove(true) no longer clobbers other CC since the engine fix.
- [x] **Passive — Headshot (`CaitlynHeadshotpassive` / `CaitlynHeadshot` / `CaitlynHeadshotMissile`):** Every 8th/7th/6th AA (lv 1/7/13, 2 stacks in brush), 150% vs champions / 250% vs minions (`CaitlynSpells.cs:26-34, 319-409, 650-696`). **Bugs:** `OnHitUnit` lacks `HIT_Miss` and `IsWard` guards (`CaitlynSpells.cs:671-675`); `CaitlynHeadshot.OnPreAttack` skips buildings but **missing `IsWard` guard** (`CaitlynSpells.cs:403`).
- [x] **Q — Piltover Peacemaker (`CaitlynPiltoverPeacemaker`):** 20–180 (+1.3 total AD), -10% per hit down to 50% (`CaitlynSpells.cs:54-92`). **Bug:** static `PeacemakerHitCount` dictionary (`CaitlynSpells.cs:20`) never cleaned up and resets on overlapping Q casts. Missing `IsWard` guard.
- [x] **W — Yordle Snap Trap (`CaitlynYordleTrap`):** Max 3 traps, 4m lifetime, 1s arm, 1.5s root, 80–280 (+0.6 AP) magic DoT over 1.5s, 9s sight (`CaitlynSpells.cs:94-150, 411-565`). **Bugs:** `CaitlynYordleTrapDebuff` applies 1 tick on activate + `0.5s` periodic ticks over `1.5s`, so the final tick can be skipped (`CaitlynSpells.cs:513-539`); `OnDeactivate` unconditionally calls `SetCanMove(true)` (`CaitlynSpells.cs:524`).
- [x] **E — 90 Caliber Net (`CaitlynEntrapment` / `CaitlynEntrapmentMissile`):** 80–280 (+0.8 AP), 50% slow 1–2s, 400 recoil (`CaitlynSpells.cs:152-222, 567-598`). Missing `IsWard` guard.
- [x] **R — Ace in the Hole (`CaitlynAceintheHole` / `CaitlynAceintheHoleMissile`):** 1s channel, 2000–3000 range, 250–700 (+2.0 bonus AD), 5s CD on cancel (`CaitlynSpells.cs:224-317, 600-632`). **CRITICAL BUG:** Uses `SpellTargetMissile` (`TargettingType=1`, `LineMissileTrackUnits=1`), verified in `SpellTargetMissile.cs:34-62` to have **zero collision checks against intervening enemy champions** — so frontline champions cannot intercept the shot!
- **Extras / Cross-Cutting:** Legacy `CBProject-Converted/Characters/Caitlyn/Scripts/CharScriptCaitlyn.cs` still exists. `AffectUntargetable` verified supported in `Spell.cs:1215` for trap cap scanning.
- **Pending To-Do:**
  - [x] **CRITICAL:** Implement enemy-champion body-block interception for `CaitlynAceintheHoleMissile` (`CaitlynSpells.cs:275-317`, `SpellTargetMissile.cs`).
  - [x] Replace static `PeacemakerHitCount` dictionary with per-cast state (`CaitlynSpells.cs:20`).
  - [x] Guarantee all 3 ticks of `CaitlynYordleTrapDebuff` apply before/on expiration and avoid unconditional `SetCanMove(true)` (`CaitlynSpells.cs:513-539`).
  - [x] Add `IsWard` guards in Headshot (`OnHitUnit` + `OnPreAttack`), Q, and E, plus `HIT_Miss` guard in `CharScriptCaitlyn.OnHitUnit`.

---

### [ ] Cassiopeia (`Cassiopeia`)

- **Files:** 1 file, ~714 lines (`Characters/Cassiopeia/CassiopeiaSpells.cs`)
- **Overview:** Patch 4.20 (4.16 Aspect of the Serpent rework) kit is accurately aligned with `.ini` data (`TwinFang` AP ratio from `Effect2Amount`, `DeadlyCadence` 75/200/400 thresholds, verified CDR/AP% stat signs, verified `IsInFront(unit, owner)` math). Minor issues: static `Instances` dictionary (cleaned up in `OnDeactivate`), `TestCube` dummy zones, missing ward guards, and unconditional `SetStunned(false)` on R deactivate.
- **Status:** Solid baseline (minor bugs)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Aspect of the Serpent (`CassiopeiaDeadlyCadence`):** 75 (+5% AP, E heal), 200 (+10% AP, 25% CDR), 400 (+30% AP, 25% CDR) (`CassiopeiaSpells.cs:339-413`; `IncPercentMagicDamageMod`/`IncPercentCooldownMod` signs verified). Uses static `Instances` dictionary (removed on deactivate).
- [ ] **Q — Noxious Blast (`CassiopeiaNoxiousBlast`):** 75–235 (+0.45 AP) over 3s, 10–30% MS on champion hit, 130 radius, 0.4s delay (`CassiopeiaSpells.cs:64-113, 415-520`). Spawns `TestCube` dummy minion; missing `IsWard` guard.
- [ ] **W — Miasma (`CassiopeiaMiasma`):** 10–30 (+0.1 AP) DPS, 25–45% slow, 2s poison, 7s expanding cloud (106→213 radius) (`CassiopeiaSpells.cs:115-171, 539-646`). Spawns `TestCube` dummy minion; missing `IsWard` guard.
- [x] **E — Twin Fang (`CassiopeiaTwinFang`):** 55–155 (+0.40–0.60 AP via `Effect2Amount`), 0.5s CD reset vs poisoned (checked on hit), +1 stack vs champion, heal `6 + level + 0.1 AP` at 75+ stacks, mana cost + 3% max mana refund on kill (`CassiopeiaSpells.cs:173-246`).
- [ ] **R — Petrifying Gaze (`CassiopeiaPetrifyingGaze`):** 150–350 (+0.5 AP), 825 range, 80° cone, 2s stun facing / 60% slow facing away (`CassiopeiaSpells.cs:248-329, 648-686`; `IsInFront(unit, owner)` verified). **Bugs:** `CassiopeiaPetrifyingGazeStun.OnDeactivate` unconditionally calls `SetStunned(owner, false)` (`CassiopeiaSpells.cs:660`); missing `IsWard` guard.
- **Extras / Cross-Cutting:** Alt form `Cassiopeia_Death` exists in game data (`cold_audit.json`) without scripts (cosmetic death model). No `CBProject-Converted` CharScript fallback.
- **Pending To-Do:**
  - [ ] Avoid unconditional `SetStunned(false)` in `CassiopeiaPetrifyingGazeStun.OnDeactivate` (`CassiopeiaSpells.cs:660`).
  - [ ] Add `IsWard` guards in Q, W, and R AoE checks.
  - [ ] Verify Twin Fang CD reset feel (on-hit vs on-cast poison check, `CassiopeiaSpells.cs:208-213`) and `Cassiopeia_Death` alt form in game client.

---

### [ ] Cho'Gath (`Chogath`)

- **Files:** 1 file, ~470 lines (`Characters/Chogath`)
- **Overview:** Full Patch 4.20 kit with accurate core damage, scaling, Feast stack growth/death loss, and minion/monster kill refund. Main defects are unconditional CC-flag restoration in Rupture, missing ward/clone guards, and unguarded FoW/shield edge cases on the Feast execute marker.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Carnivore (`Carnivore`):** Implemented in `CharScriptChogath.OnKill` (`17 + 3*lvl` HP, `3.25 + 0.25*lvl` mana). No guard against killing wards/structures/TestCube dummies.
- [ ] **Q — Rupture (`Rupture`):** Numbers match 4.20 (`80/135/190/245/305 + 1.0 AP`, 0.625s delay, 1s knockup, 60% slow for 1.5s after landing via 2.5s total duration). **Bugs:** `RuptureLaunch.OnDeactivate` unconditionally calls `SetCanAttack/SetCanCast/SetCanMove(owner, true)` (`ChogathSpells.cs:289`), overwriting overlapping CC; `RuptureSlow` (`ChogathSpells.cs:93`) overlaps the knockup instead of starting after landing; `GetUnitsInArea` hits wards (`AffectMinions` without `IsWard` guard).
- [ ] **W — Feral Scream (`FeralScream`):** `75/125/175/225/275 + 0.7 AP`, `1.5/1.75/2/2.25/2.5s` silence; relies on `FeralScream.ini` `CastConeAngle=28`, `CastConeDistance=650`. Guards `IsBuilding` (`ChogathSpells.cs:123`), missing `IsWard` guard.
- [ ] **E — Vorpal Spikes (`VorpalSpikes`):** Toggle spawns `VorpalSpikesMissle..6` (ExtraSlots 0..5) scaling with Feast stacks (`20/35/50/65/80 + 0.3 AP`). Auto-enables at rank 1. **Bugs:** Missing `SpellToggleSlot = 3` in buff metadata; `OnHitUnit` (`ChogathSpells.cs:327`) and `VorpalSpikesMissleBase` (`ChogathSpells.cs:175`) do not exclude `IsWard`.
- [ ] **R — Feast (`Feast`):** `300/475/650 + 0.7 AP` true dmg to champions, `1000 + 0.7 AP` to non-champions, `+90/120/150` HP per stack (max 6), loses `(stacks+1)/2` on death, 50% CD & mana refund on non-champion kill (`ChogathSpells.cs:249`). **Bugs:** `IsBuilding` (`ChogathSpells.cs:209`) doesn't guard `IsWard`/clones; `FeastMarker` (`ChogathSpells.cs:370,466`) attaches `feast_tar_indicator.troy` with `TeamId.TEAM_UNKNOWN` to any enemy champ within 1500f with **no visibility/stealth check** (can reveal FoW enemies) and ignores shields when comparing `GetHealth(unit) <= threshold`.
- **Extras / Cross-Cutting:** Clean `ChogathKit` helper, no static mutable state leaks, no TODOs/FIXMEs. Minor: `ChogathKit.IsBuilding` doesn't cover `IsWard`.
- **Pending To-Do:**
  - [ ] Stop `RuptureLaunch.OnDeactivate` (`ChogathSpells.cs:289`) from unconditionally clearing `CanAttack`/`CanCast`/`CanMove` over other CC.
  - [ ] Add `IsWard` filtering to `Rupture`, `FeralScream`, `VorpalSpikes`, `Feast`, and `Carnivore`.
  - [ ] Guard `FeastMarker` (`ChogathSpells.cs:466`) with team visibility/stealth check and account for shields; restrict particle to Cho'Gath's team.
  - [ ] Set `SpellToggleSlot = 3` on `Buffs.VorpalSpikes` and verify `RuptureSlow` interaction with tenacity/cleanse.

---

### [ ] Corki (`Corki`)

- **Files:** 1 file, ~762 lines (`Characters/Corki`)
- **Overview:** Complete Patch 4.20 kit including Q lob reveal, W fire trail, E armor-shredding cone, and R 7-charge ammo + Big One system. Major flaws are E using a 180° hemisphere instead of a cone and R having no HUD charge/Big One counter.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Hextech Shrapnel Shells (`RapidReload`):** +10% total AD true damage on attacks vs non-buildings. Minor: no `IsWard` guard.
- [ ] **Q — Phosphorus Bomb (`PhosphorusBomb`):** `80/130/180/230/280 + 0.5 bonus AD + 0.5 AP`, range 825, radius 250, 6s non-stealth reveal. **Minor bugs:** `AddPosPerceptionBubble` uses `275f` vs `250f` radius (`CorkiSpells.cs:25`); hits wards (`AffectMinions` without `IsWard` guard).
- [ ] **W — Valkyrie (`CarpetBomb`):** 800 range, `60/90/120/150/180 + 0.4 AP` DPS trail (2.5s patches, 0.5s ticks with 0.45s burn gate). **Bugs:** Hardcodes `speed = 975f` (`CorkiSpells.cs:203`) vs `CarpetBomb.ini` `MissileSpeed=700`; `dashDuration` is time-estimated instead of tied to dash completion (wall-stops/CC keep spawning patches); no `CanCast()`/`GetCanMove` check; no `IsWard` guard.
- [ ] **E — Gatling Gun (`GGun`):** `20/32/44/56/68 + 0.4 bonus AD` physical DPS, `2/4/6/8/10` armor shred/sec up to 8 stacks for 2s. **Major bug:** Uses `IsInFront(corki, unit)` (`CorkiSpells.cs:628`), which is a **180° hemisphere** instead of Gatling Gun's narrow forward cone (~35° half-angle). Also no `IsWard` guard, and `rank` is frozen at cast time.
- [ ] **R — Missile Barrage (`MissileBarrage`):** 7-charge ammo (`12/10/8s` recharge scaled by CDR), every 3rd missile is Big One (+50% dmg, 300 vs 150 radius), `100/180/260 + 0.2/0.3/0.4 total AD + 0.3 AP`. **Major bug:** Zero HUD ammo counter or Big One indicator (`charges`/`shotsFired` are purely C# ints; `Buff.SetCounter` is never called). **Other bugs:** `MissileBarrageAmmo.Instances` is a `static readonly Dictionary<uint, MissileBarrageAmmo>` (`CorkiSpells.cs:674`); race on first R level-up because the buff is only added in `RapidReload.OnUpdateActions()`, causing an immediate cast to fail `TryConsumeCharge` (`CorkiSpells.cs:261`); `MissileBarrageMissile`/`MissileBarrageMissile2` only check `target.Team == owner.Team` (no `IsWard`/building guard). Note: `1225f` range matches 4.20 tooltip (vs `.ini` 1300/1500).
- **Extras / Cross-Cutting:** `GGSpray` (ExtraSpell1) is an empty metadata stub. Dummy `TestCube` minions are cleaned up via `KillDummy`.
- **Pending To-Do:**
  - [ ] Replace `IsInFront` (`CorkiSpells.cs:628`) with a proper cone-angle dot-product check for `GGun`.
  - [ ] Add `Buff.SetCounter(charges)` and a Big One visual/buff indicator to `MissileBarrageAmmo`.
  - [ ] Register `MissileBarrageAmmo` on `OnLevelUpSpell(3)` (eliminating the first-tick cast race) and move instance state off static `Dictionary`.
  - [ ] Tie `CarpetBombDash` patch spawning to actual dash lifecycle instead of estimated `dashDuration`; check `CarpetBomb.ini` dash speed (700 vs 975).
  - [ ] Add `IsWard`/building guards across Q/W/E/R/passive.

---

### [ ] Darius (`Darius`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `122` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Darius/Spells/` · 1 `ExtraSpells` · 10 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Hemorrhage (`DariusHemoMarker`):** Not implemented. Darius aims his attacks strategically, causing his target to bleed. This effect stacks up to five times.
- [ ] **Q — Decimate (`DariusCleave`):** Not implemented (CD `8`, Cost `40/40/40/40/40`, Range `270`).
- [ ] **W — Crippling Strike (`DariusNoxianTacticsONH`):** Not implemented (CD `10`, Cost `30/35/40/45/50`, Range `300`).
- [ ] **E — Apprehend (`DariusAxeGrabCone`):** Not implemented (CD `6`, Cost `45/45/45/45/45`, Range `550`).
- [ ] **R — Noxian Guillotine (`DariusExecute`):** Not implemented (CD `120`, Cost `100/100/100/0/0`, Range `475`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `DariusNoxianTacticsONHAttack`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Darius/Spells/`.
  - [ ] Implement `CharScriptDarius` + Passive (`Hemorrhage`).
  - [ ] Implement Q (`DariusCleave`), W (`DariusNoxianTacticsONH`), E (`DariusAxeGrabCone`), and R (`DariusExecute`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Darius"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Diana (`Diana`)

- **Files:** 1 file, ~464 lines (`Characters/Diana`)
- **Overview:** Core Q-W-E-R loop and Moonsilver Blade passive work, with accurate base numbers from 4.20 `.ini`. Suffers from 5 static mutable collections that leak across matches, incorrect W shield refresh math, missing vision on Q/E, and missing death/building/ward guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `4e2a83b9`, `83d9a3cf`, `f578e7ef`.
  - Still open: Q during the R dash stops the dash early (engine), the R damage still lands; User's change kept: W orbs are cast with Diana herself as the target.
  - Play-test: (1) Q, E and R on Sivir with her shield up: no damage, no Moonlight, no pull; (2) W: three orbs circle her and the shield appears as before.
  - Check in the game client: crescent shape and side (120 degree arc is a chosen value); Moonfall visual and animation; orbs orbiting Diana.
  - Audit claims below that testing or code reading disproved: audit missed that Q never reached the cursor and E did nothing at all.
- [x] **Passive — Moonsilver Blade (`DianaPassive`):** +20% AS; 3rd hit within 3.5s cleaves `20..250 + 0.8 AP` magic dmg. **Bugs:** `CharScriptDiana.OnHitUnit` (`DianaSpells.cs:428`) only skips `BaseTurret` — misses `ObjBuilding` (inhibitors/nexus) and `IsWard` on both primary hit and cleave AoE. No cleave/3rd-hit-ready particle FX.
- [x] **Q — Crescent Strike (`DianaArc`):** `60/95/130/165/200 + 0.7 AP`, 3s Moonlight. **Bugs:** `DianaKit` holds 5 static mutable collections (`ArcHits`, `OrbsPopped`, `ShieldBase`, `ShieldEnd`, `PoppedMissiles` at `DianaSpells.cs:17-21`) with no death/disconnect/match cleanup; `DianaMoonlight` applies **no unit perception bubble** (doesn't reveal marked non-stealthed targets); `DianaArcThrow` proximity loop doesn't filter `IsWard`; `DianaArcThrowOuter` (`DianaSpells.cs:114`) is an empty stub.
- [x] **W — Pale Cascade (`DianaOrbs`):** 3 orbiting missiles (`22/34/46/58/70 + 0.2 AP`), shield (`40/55/70/85/100 + 0.3 AP`, 5s). **Bugs:** When the 3rd orb pops (`DianaSpells.cs:188`), it **replaces** the shield with `shield * 2f` for only remaining time `left`, instead of *adding* the second shield onto the *remaining* shield and refreshing duration to 5s (grants free shield HP if the first shield was damaged); no `IsWard` guard (wards pop orbs).
- [x] **E — Moonfall (`DianaVortex`):** Pulls enemies and slows `35/40/45/50/55%` for 2s. **Bugs:** Only skips `BaseTurret` (`DianaSpells.cs:207`) — no `ObjBuilding`/`IsWard`/epic-monster guard; **missing pull reveal** and VFX; buff misleadingly named `DianaVortexStun` (slow only).
- [x] **R — Lunar Rush (`DianaTeleport`):** `100/160/220 + 0.6 AP`, resets CD if target has Moonlight, strips Moonlight from others in `2500f`. **Bugs:** Damage, CD reset, and Moonlight strip all run in a delayed `CreateTimer` (`DianaSpells.cs:257-267`) with **no death check on Diana** (dying mid-dash still damages and resets R); no `IsWard`/`ObjBuilding`/`BaseTurret` guard on `TargetExecute`.
- **Extras / Cross-Cutting:** `DianaBasicAttack2`/`3` are empty stubs. All 5 `DianaKit` static collections risk leaking memory across matches.
- **Pending To-Do:**
  - [ ] Replace the 5 static collections on `DianaKit` (`DianaSpells.cs:17-21`) with `ConditionalWeakTable` or per-cast state.
  - [x] Fix W 3rd-orb shield refresh (`DianaSpells.cs:188`) to add `shield` to remaining shield amount and refresh duration to 5s.
  - [x] Add `AddUnitPerceptionBubble` (non-stealth) to `DianaMoonlight` and reveal to `DianaVortex`.
  - [x] Guard `DianaTeleport`'s timer callback against `owner.Stats.IsDead` and add `ObjBuilding`/`IsWard` guards across passive, Q, W, E, R.
  - [ ] Add visual FX for Moonsilver Blade 3rd-hit ready/cleave and Moonfall.

---

### [ ] Dr. Mundo (`DrMundo`)

- **Files:** 1 file, ~456 lines (`Characters/DrMundo`)
- **Overview:** Clean, accurate 4.20 kit with proper HP costs (verified `IncHealth` with negative delta works in engine), Q 50% refund + non-champ cap, W tenacity, E missing-HP AD, and R regen/MS. Small defects: Q range slightly short, W first tick is free, missing ward guard on Q/W, and heal ticks inside `OnUpdateStats`.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Adrenaline Rush (`Nevershade`):** `0.3%` max HP/sec. Minor: ticks inside `OnUpdateStats()` (`DrMundoSpells.cs:251`) instead of `OnUpdateActions()` (calls `TakeHeal`/`OnHeal` from stats pass).
- [ ] **Q — Infected Cleaver (`InfectedCleaverMissileCast` / `InfectedCleaverMissile`):** `max(80..280, 15..25% cur HP)`, capped `300/400/500/600/700` vs non-champions (`DrMundoSpells.cs:51,83`), 40% slow 2s, 50% HP-cost refund on hit, `CanCast()` checks HP > cost. **Bugs:** Cast projects `975f` (`DrMundoSpells.cs:43`) instead of `.ini` missile range `1050f`; no `IsWard` guard (hits/refunds on wards).
- [ ] **W — Burning Agony (`BurningAgony`):** Toggle AoE magic dmg (`35/50/65/80/95 + 0.2 AP`), HP cost `10/15/20/25/30`, tenacity `10/15/20/25/30%` via `OnAllowAdd`. **Bugs:** `OnActivate` calls `DealAgonyTick(payCost: false)` (`DrMundoSpells.cs:330`), allowing free instant AoE damage on toggle-on with 0 HP cost; no `IsWard` guard.
- [ ] **E — Masochism (`Masochism` / `DrMundoMasochismAttack`):** `40/55/70/85/100` flat AD + `0.4/0.55/0.7/0.85/1.0` AD per 1% missing HP for 5s, HP cost `25/35/45/55/65`. Note: `DrMundoMasochismAttack` passes `ignoreDamageCrit: false` (crittable) and `DAMAGE_SOURCE_ATTACK` (triggers on-hit).
- [x] **R — Sadism (`Sadism`):** 20% current HP cost, `40/50/60%` max HP over 12s, `15/25/35%` MS. Minor: ticks inside `OnUpdateStats()` (`DrMundoSpells.cs:429`) instead of `OnUpdateActions()`.
- **Extras / Cross-Cutting:** No static mutable state leaks, no TODOs/FIXMEs.
- **Pending To-Do:**
  - [ ] Fix Q cast projection distance (`DrMundoSpells.cs:43`) from `975f` to `1050f` and add `IsWard` guards on Q and W.
  - [ ] Decide whether `BurningAgony` initial tick (`DrMundoSpells.cs:330`) should wait for the tick interval or charge HP cost.
  - [ ] Move `IncHealth` ticks in `Nevershade` (`DrMundoSpells.cs:251`) and `Sadism` (`DrMundoSpells.cs:429`) from `OnUpdateStats` to `OnUpdateActions`.

---

### [ ] Draven (`Draven`)

- **Files:** 5 files, ~891 lines (`Characters/Draven`: `DravenDot.cs`, `DravenDoubleShot.cs`, `DravenFury.cs`, `DravenSpinning.cs`, `DravenUltimate.cs`)
- **Overview:** One of the cleanest scripts in the repo: uses `ConditionalWeakTable` (`AxeStates.For`), handles both `Wicked Blades` (config flag) and `Adoration`, tracks dual axes per hand, and guards wards/structures on Q and passive. Remaining issues are minor mechanical polish, additive slow math, and `Info` log spam on every cast.
- **Status:** Solid baseline
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 8).** Tested headless; no separate review. Commits: `91465f8f`.
  - Still open: R turns around at once on a champion instead of slowing down first.
  - Play-test: (1) R through a ward: it flies on without an effect on the ward; (2) Wicked Blades bleed shows and ticks once a second.
- [ ] **Passive — Wicked Blades / League of Draven (`DravenDot` / `DravenAxeController`):** Dual implementation gated by `Game.Config.UseWickedBlades` (`DravenDot.cs:51`). Wicked Blades uses a mathematically clean `BleedPool` (`30 + 4*level` over 4s, skips expiry-frame cashout bug). Adoration grants `+50 + 2*stacks` on champ kill, halves on death, +1 on minion kill/axe catch. Matches 4.20.
- [x] **Q — Spinning Axe (`DravenSpinning`):** `0.45..0.85` total AD, dual-hand animations, proper turret refresh without consuming axe, proper `IsWard` guard, `LeftReturnSlot = 11` workaround for item/ward extra-slot collision (`DravenSpinning.cs:33`). Fixed in `54529bab`: `ContentManager.FindCharacterFile` case-sensitivity fix restored `DravenBasicAttack` lookup, and the old bot-only auto-catch mode was removed.
- [ ] **W — Blood Rush (`DravenFury`):** `20/25/30/35/40%` AS for 3s, `40/45/50/55/60%` decaying MS for 1.5s, ghosted. Resets on real axe catch. Minor: `Buff.SetStatusEffect(StatusFlags.Ghosted, true)` is not explicitly cleared in `OnDeactivate` (verify engine auto-clear).
- [ ] **E — Stand Aside (`DravenDoubleShot`):** `70/105/140/175/210 + 0.5 bonus AD`, `20/25/30/35/40%` slow 2s, 200 knockaside, skips wards (`IsWard`/`IsPlacedWard`). **Minor bug:** `DravenDoubleBump` (`DravenDoubleShot.cs:67`) uses **additive** `IncPercentMovementSpeedMod(owner, -slow)` instead of multiplicative `IncPercentMultiplicativeMovementSpeedMod`.
- [ ] **R — Whirling Death (`DravenRCast` / `DravenRDoublecast` / `DravenR`):** `175/275/375 + 1.1 bonus AD`, 8% decay per hit (min 40%), resets on return, recast swaps slot cleanly and restores CD on return/end. **Minor bugs:** Calls `line.ReturnToCaster()` immediately on champ hit (`DravenUltimate.cs:96`) rather than slowing to a reverse; no `IsWard`/building guard on `DravenR.TargetExecute`.
- **Extras / Cross-Cutting:** Debug `LoggerProvider.GetLogger().Info(...)` spam on every Q, W, E, R, and R2 cast (`DravenDoubleShot.cs:15`, `DravenFury.cs:13`, `DravenSpinning.cs:212`, `DravenUltimate.cs:8,40`).
- **Pending To-Do:**
  - [ ] Switch `DravenDoubleBump` (`DravenDoubleShot.cs:67`) to `IncPercentMultiplicativeMovementSpeedMod`.
  - [ ] Remove/downgrade `Info` cast log spam across Q/W/E/R/R2.
  - [ ] Add `IsWard`/building guard to `DravenR.TargetExecute` and verify `DravenFury` ghosting clears on expiry.

---

### [ ] Elise (`Elise`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `60` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Elise/Spells/` · 1 `ExtraSpells` · 20 unlisted spell INIs · Alt forms: `EliseSpider`
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Alt form `EliseSpider` (plus `EliseSpiderling` pet folder) exists in `GameClient/DATA/Characters/` — requires Human + Spider Q/W/E kits and R form swap.
- [ ] **Passive — Spider Swarm (`ElisePassive`):** Not implemented. Human Form: When Elise's spells hit an enemy, she readies a Spiderling.Spider Form: Elise summons her Spiderlings to attack nearby foes.
- [ ] **Q — Neurotoxin / Venomous Bite (`EliseHumanQ`):** Not implemented (CD `6`, Cost `80/85/90/95/100`, Range `625`).
- [ ] **W — Volatile Spiderling / Skittering Frenzy (`EliseHumanW`):** Not implemented (CD `12`, Cost `60/70/80/90/100`, Range `950`).
- [ ] **E — Cocoon / Rappel (`EliseHumanE`):** Not implemented (CD `14`, Cost `50/50/50/50/50`, Range `1100`).
- [ ] **R — Spider Form (`EliseR`):** Not implemented (CD `4`, Cost `0/0/0/0/0`, Range `20`).
- [ ] **Spider Form (`EliseSpider`) & Spiderlings (`EliseSpiderling`):** Not implemented (Spider Q/W/E + Rappel untargetability + pet AI).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `EliseSpiderQCast`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Elise/Spells/`.
  - [ ] Implement `CharScriptElise` + Passive (`Spider Swarm`).
  - [ ] Implement Q (`EliseHumanQ`), W (`EliseHumanW`), E (`EliseHumanE`), and R (`EliseR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Elise"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Evelynn (`Evelynn`)

- **Files:** 1 file, ~611 lines (`Characters/Evelynn`)
- **Overview:** Complete 4.20 kit with stealth + mana regen + red/yellow eye proximity, Q line spikes, W cleanse/passive stacks/kill reset, E double on-hit strike, and R % current HP nuke + shield. Notable bugs: stealth ignores true sight/turrets/pink wards, static mutable dicts (with null-missile collision key `0`), missing ward guards, and R executes instantaneously with no range clamp/VFX.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Shadow Walk (`EvelynnPassive` / `EvelynnStealthMarker`):** 6s out-of-combat stealth, 1% max mana/s regen, red/yellow eyes at 600/800f. **Major bug:** Only checks `EnemyChampions` within 600f — enemy **turrets** and **Vision (pink) Wards / true sight** never reveal Evelynn. **Minor:** Hardcodes `owner.Team == TEAM_ORDER ? TEAM_CHAOS : TEAM_ORDER` (`EvelynnSpells.cs:392`).
- [ ] **Q — Hate Spike (`EvelynnQ` / `HateSpikeLineMissile`):** `30/45/60/75/90 + 35..55% AP + 50..70% bonus AD`, prioritizes last victim -> lowest champ -> nearest. **Bugs:** `EvelynnKit.Pick` hits enemy **wards** (no `IsWard` guard); `SpikeHits` uses key `missileNetworkID?.NetId ?? 0` (`EvelynnSpells.cs:112`), so null-missile casts collide in bucket `0` forever; `LastVictim` and `SpikeHits` are static mutable dictionaries (`EvelynnSpells.cs:16-17`) with no disconnect/end-of-game cleanup.
- [x] **W — Dark Frenzy (`EvelynnW`):** Cleanses slows, active `30/40/50/60/70%` MS (3s), passive `4/8/12/16/20` flat MS x4 stacks (3s), resets on champ kill/assist. Minor: `EvelynnWPassive` keeps `flatSpeed` captured from stack 1 if W is leveled up while stacks are active.
- [ ] **E — Ravage (`EvelynnE`):** Two physical on-hit strikes totaling `70/110/150/190/230 + 1.0 bonus AD + 1.0 AP`, `60/75/90/105/120%` AS for 3s. **Bugs:** `NextVictim` has no `IsWard` guard; aborted cast (`EvelynnSpells.cs:166`) resets CD to 0 without refunding mana; doesn't check `BreakSpellShields` before granting AS buff.
- [ ] **R — Agony's Embrace (`EvelynnR` / `EvelynnRHeal` / `EvelynnRNuke`):** `15/20/25% + 0.01% AP` current HP magic dmg (capped `1000` vs neutral), `30/50/70%` slow 2s, `150/225/300` shield per champ hit (6s). **Bugs:** Both `EvelynnRHeal` and `EvelynnRNuke` execute instantaneously in `SelfExecute` with no VFX, no cast-range clamp (`650f`), and no `BreakSpellShields`; `EvelynnRShield` (`EvelynnSpells.cs:490`) doesn't auto-remove when `shield.Amount <= 0`; no `IsWard` guard in `EvelynnRNuke`.
- **Extras / Cross-Cutting:** Static `LastVictim`/`SpikeHits` dicts need cleanup / `ConditionalWeakTable`.
- **Pending To-Do:**
  - [ ] Add true-sight detection (enemy turrets within range, Vision Wards, true-sight debuffs) to `EvelynnStealthMarker`.
  - [ ] Replace static `LastVictim`/`SpikeHits` (`EvelynnSpells.cs:16-17`) with per-instance/`ConditionalWeakTable` storage and fix null-missile key `0`.
  - [ ] Add `IsWard` guards in `EvelynnKit.Pick`, `EvelynnE.NextVictim`, and `EvelynnRNuke`.
  - [ ] Clamp `EvelynnR` target position to `650f`, add `BreakSpellShields` and VFX, and remove `EvelynnRShield` when depleted.
  - [ ] Refund mana on aborted `EvelynnE` (`EvelynnSpells.cs:166`).

---

### [ ] Ezreal (`Ezreal`)

- **Files:** 1 file, ~323 lines (`Characters/Ezreal`)
- **Overview:** Compact implementation of Q/W/E/R + Rising Spell Force. Core damage formulas match 4.20 `.ini`, but has several real bugs: shared instance fields corrupted by overlapping casts, missing 1s channel on R, passive stack limited to 1 per cast on W/R, missing ward/building guards, and missing E VFX.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `39ed2533`, `af6499c7`.
  - **Bug found in your play-test (2026-12-26), open:** Q plays the cast animation twice and shows two projectiles. Fix after batch 8.
  - Still open: Hit counters are kept per spell, not per missile; harmless because shots cannot overlap.
  - Play-test: (1) Passive: attack speed rises by 10% per spell hit, up to 50%; (2) Q hits lower the other cooldowns; (3) E into a wall: he ends on open ground and the bolt hits someone.
- [x] **Passive — Rising Spell Force (`EzrealRisingSpellForce`):** +10% AS per stack, max 5, 6s. Accurate stat bonus.
- [ ] **Q — Mystic Shot (`EzrealMysticShot` / `EzrealMysticShotMissile` / `EzrealMysticShotPulseMissile`):** `35/55/75/95/115 + 1.1 total AD + 0.4 AP`, on-hit physical dmg, -1s CD on all 4 slots. **Bugs:** Instance field `bool reduced;` (`EzrealSpells.cs:59`) is reset in `SelfExecute()` on a shared `SpellScript` instance — casting Q before the previous missile lands resets `reduced` for the first missile; no `IsWard`/`BaseTurret`/`ObjBuilding` guard (hits, refunds CD, and grants passive stack on structures/wards).
- [x] **W — Essence Flux (`EzrealEssenceFlux` / `EzrealEssenceFluxMissile`):** `70/115/160/205/250 + 0.8 AP` to enemy champs, `20/25/30/35/40%` AS 5s to ally champs. **Bugs:** Shared instance field `bool stacked;` (`EzrealSpells.cs:120`) caps passive gain to 1 stack per cast (in 4.20, grants 1 stack per champion hit); stale comment ("slowed in attack speed") and dead unused class `Buffs.EzrealEssenceFluxMissile` (`EzrealSpells.cs:298`) — note 4.20 correctly removed the enemy AS slow.
- [x] **E — Arcane Shift (`EzrealArcaneShift` / `EzrealArcaneShiftMissile`):** 475 blink + homing bolt (`75/125/175/225/275 + 0.75 AP`) within `750f`. **Bugs:** Targets enemy **wards** (no `IsWard` guard); `TeleportToPosition` (`EzrealSpells.cs:172`) has no wall/walkability check; no blink/impact VFX.
- [x] **R — Trueshot Barrage (`EzrealTrueshotBarrage`):** `350/500/650 + 1.0 bonus AD + 0.9 AP`, -10% per hit down to 30%. **Major bugs:** **Missing 1.0s channel/cast windup** (`MetaData` has no `ChannelDuration = 1f` and `.ini` has `ChannelDuration=0`); shared instance fields `int hits; bool stacked;` (`EzrealSpells.cs:221-222`) get wiped mid-flight if R is recast before the first barrage leaves the map; caps passive gain to 1 stack instead of 1 per enemy hit; no `IsWard` guard (wards trigger falloff).
- **Extras / Cross-Cutting:** No static mutable dicts, clean local `EzrealMysticShotPulseMissile` override.
- **Pending To-Do:**
  - [ ] Track `reduced`/`stacked`/`hits` per `SpellMissile` (e.g. `ConditionalWeakTable<SpellMissile, ...>`) instead of shared fields (`EzrealSpells.cs:59,120,221-222`).
  - [x] Add 1.0s channel windup to `EzrealTrueshotBarrage`.
  - [x] Grant passive stacks per unit/champ hit on W and R (matching 4.20 tooltip).
  - [x] Add `IsWard` (and structure) guards to Q, E target selection, and R.
  - [x] Add walkability check and VFX to `EzrealArcaneShift`; remove dead `Buffs.EzrealEssenceFluxMissile` (`EzrealSpells.cs:298`) and fix stale W comment.

---

### [ ] Fiddlesticks (`FiddleSticks`)

- **Files:** 1 file, ~375 lines (`Characters/Fiddlesticks`)
- **Overview:** Core Q-W-E-R and Dread passive match Patch 4.20 numbers. Real bugs include W healing off raw pre-mitigation damage (and no True Sight on drained target), E storing bounce count on Fiddlesticks himself (corrupting overlapping casts), R doing 11 ticks instead of 10, and missing spell-shield/ward guards across the kit.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Dread (`Paranoia` / `ParanoiaMissChance`):** -10 MR aura in 800f radius. Minor: applies to wards (`AffectMinions` without `IsWard` guard).
- [ ] **Q — Terrify (`Terrify`):** Fear `1.25/1.5/1.75/2/2.25s`. Missing `BreakSpellShields(target)`.
- [ ] **W — Drain (`Drain` / `DrainChannel`):** 5s channel, `60/90/120/150/180 + 0.45 AP` per second (0.5s ticks), heals `60/65/70/75/80%`. **Major bug:** `IncHealth(owner, damage * (data.Effect3Amount[rank] / 100f), owner)` (`FiddlesticksSpells.cs:98`) heals from **raw pre-mitigation damage**, ignoring MR, shields, and invulnerability. **Other bugs:** Leash is `650f` (matches `DrainChannel.ini`, slightly shorter than live 4.20's 750f); no True Sight / unit perception bubble on drained target; no `BreakSpellShields` or `IsWard` guard.
- [ ] **E — Dark Wind (`FiddlesticksDarkWind` / `FiddleSticksDarkWindMissile`):** `65/85/105/125/145 + 0.45 AP`, 1.2s silence, 5 bounces, 1.5x vs non-champions/non-turrets. **Major bug:** Bounce counter is stored as a buff on Fiddle (`Buffs.FiddleSticksDarkWindMissile`, `FiddlesticksSpells.cs:168`), so casting E while another E is bouncing corrupts both casts' bounce counts. **Other bugs:** Bounce selection always picks the first/nearest unit (never prioritizes unhit targets); no `IsWard` guard (bounces to wards for 1.5x dmg); no `BreakSpellShields` before applying silence.
- [ ] **R — Crowstorm (`Crowstorm`):** 1.5s channel, blink, 5s AoE `125/225/325 + 0.45 AP` per second (0.5s ticks, 400f radius). **Bugs:** `nextTick = GetGameTime()` (`FiddlesticksSpells.cs:279`) ticks immediately at t=0 plus every 0.5s for 5s = **11 ticks instead of 10** (+10% extra dmg); `TeleportToPosition` (`FiddlesticksSpells.cs:219`) has no distance clamp or walkability check; no `IsWard` guard.
- **Extras / Cross-Cutting:** `FiddleSticksDarkWindMissile` buff has `PersistsThroughDeath = true` (unnecessary for an active bounce counter).
- **Pending To-Do:**
  - [ ] Compute `Drain` heal (`FiddlesticksSpells.cs:98`) from actual post-mitigation damage dealt and add True Sight bubble on `drained`.
  - [ ] Track `DarkWind` bounce count per missile/cast instead of via a buff on Fiddlesticks (`FiddlesticksSpells.cs:168`).
  - [ ] Fix `Crowstorm` tick timing (`FiddlesticksSpells.cs:279`) to deal 10 ticks over 5s and clamp/validate `TeleportToPosition` (`FiddlesticksSpells.cs:219`).
  - [ ] Add `BreakSpellShields` on Q/W/E and `IsWard` guards across passive/W/E/R.

---

### [ ] Fiora (`Fiora`)

- **Files:** 1 file, ~688 lines (`Characters/Fiora`)
- **Overview:** Full pre-rework Patch 4.20 kit is wired, **but** has several severe gameplay bugs: `StruckDanceTargets` is a global static `HashSet` colliding between two Fioras, R aborts immediately if `_primary` dies, R bonus AD ratio is 0.75 (from `.ini`) instead of 4.20's 0.9, `FioraBasicAttack2` drops all bonus AD, `FioraFlurryDummy` doesn't multiply MS by stacks, and Riposte parries caster minions and turrets.
- **Status:** Has major gaps / bugs
- **Progress (2026-12-25): On `main`, awaiting play-test.** Commits: `28cf6406`, `c0f5e212`.
  - Still open: R bonus AD ratio kept at 0.75 (FioraDance.ini); 4.20 Data Dragon says 1.2 and the plan says 0.9: needs a decision; Q dash can miss a target that moves more than 125 while dashing; No permanent passive icon buff; E stacks are granted on attack launch / Lunge cast rather than on hit; R ends early when the primary target turns untargetable and no other enemy champion is within 400 (e.g. two Fioras ulting each other); 4.20 behaviour unconfirmed.
  - Check in the game client: R strike animations and Fiora_Dance_tar particle; R teleports between targets.
  - Audit claims below that testing or code reading disproved: FioraBasicAttack2 keeps bonus AD (same 249.3 raw as the normal attack); FioraFlurryDummy already scales with stacks (350 > 402.5 > 447 move speed); Passive stacks already heal once per stack.
- [x] **Passive — Duelist (`FioraDuelistHotParticle` / `FioraDuelistHotParticle2`):** `(7 + lvl) / 6` HP/s over 6s, stacks 4x vs champs, 1x vs non-champs. **Bugs:** `CharScriptFiora.OnDealDamage` triggers regen on buildings/wards/self-damage; `ExecutePeriodically(1f, ref _tick, false)` over a 6s buff misses the 6th tick (`5/6` heal); no permanent passive icon buff on Fiora.
- [x] **Q — Lunge (`FioraQ` / `FioraQLunge`):** `40/65/90/115/140 + 0.6 bonus AD`, free recast within 4s. **Bugs:** Double `0.05s` timer race between `FioraKit.Lunge` and `FioraQCD.OnDeactivate` can overwrite Q cooldown on recast at expiry; `FioraQDash` whiffs damage if target moves > `125f` away before landing; no `BreakSpellShields` or `IsWard` guard.
- [x] **W — Riposte (`FioraRiposte`):** Passive `+15/20/25/30/35` AD; Active parries next AA within 1.5s, reflects `60/110/160/210/260 + 1.0 AP`. **Major bug:** `OnBeingHit` (`FioraSpells.cs:364`) has **no filter** excluding small minions/monsters (tooltip: champions, large monsters, large minions only) and explicitly parries **turrets** (`slot 4`). Missing `BreakSpellShields`.
- [x] **E — Burst of Speed (`FioraFlurry`):** `+60/75/90/105/120%` AS for 3s, `+7/9/11/13/15%` MS per AA/Q up to 3 stacks, kill reset / assist half-base refund. **Major bug:** `FioraFlurryDummy.OnUpdateStats` (`FioraSpells.cs:446`) never multiplies `bonus` by stack count — 3 stacks give only 1 stack's MS (`7..15%` instead of `21..45%`). Also adds stacks on cast/windup rather than on hit.
- [x] **R — Blade Waltz (`FioraDance` / `FioraDanceStrike`):** 5 strikes, `125/255/385` base, 40% repeat dmg. **Major bugs:**
  1. `FioraKit.StruckDanceTargets` (`FioraSpells.cs:19`) is a **global static `HashSet<uint>`** with no per-caster key — collides between two Fioras and leaks across matches.
  2. `FioraDance.Strike` (`FioraSpells.cs:518`) cancels the entire ult if `_primary` dies (`IsDead(_primary)`), instead of continuing to hit nearby enemy champions.
  3. Uses `data.Coefficient` (`0.75` in `FioraDance.ini`) instead of Patch 4.20's **`0.9` bonus AD** per strike (after 4.20's nerf from 1.2 -> 0.9).
  4. Uses `DAMAGE_SOURCE_SPELL` instead of triggering **on-hit effects** (Tiamat/Hydra/lifesteal).
  5. `Lock(false)` in `OnDeactivate` unconditionally restores `CanMove`/`CanAttack`/`Targetable` over overlapping CC.
- **Extras / Cross-Cutting:** **Major bug:** `FioraBasicAttack2` / `FioraBasicAttackFast` (`FioraSpells.cs:169`) deal `GetBaseAttackDamage(owner)` instead of `GetTotalAttackDamage(owner)` — **dropping 100% of bonus AD** on those basic attack slots!
- **Pending To-Do:**
  - [x] Fix `FioraBasicAttack2` (`FioraSpells.cs:169`) to use `GetTotalAttackDamage(owner)`.
  - [x] Replace static `FioraKit.StruckDanceTargets` (`FioraSpells.cs:19`) with per-cast/per-buff storage.
  - [ ] Keep `FioraDance` going if `_primary` dies (pick another enemy champ in 400f), fix bonus AD ratio to `0.9` (verify against 4.20 patch notes), and trigger on-hit effects per strike.
  - [x] Multiply `FioraFlurryDummy` MS bonus by stack count (`FioraSpells.cs:446`).
  - [x] Filter `FioraRiposte.OnBeingHit` (`FioraSpells.cs:364`) to champions, large monsters, and large minions (remove turret parry).
  - [x] Guard `CharScriptFiora.OnDealDamage` against buildings/wards and fix `FioraDuelistHotParticle` missing 6th tick.

---

### [ ] Fizz (`Fizz`)

- **Files:** 1 file, ~747 lines (`Characters/Fizz`)
- **Overview:** Complete Patch 4.20 kit (note: 20% R dmg amp was Patch 5.2, so correctly omitted). Real bugs: E grants invulnerability instead of untargetability only (blocks DoTs/Ignite), E2 immediately removes untargetability and starts CD before landing, W DoT misses 6th tick, R fish on ground/champ detonates immediately on death/cleanse, and shared `attached` field on R missile.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `3b4870a6`, `6ec4f629`.
  - Play-test: (1) Q through an enemy; (2) E, then E again to hop; (3) R onto an enemy and onto empty ground.
  - Check in the game client: E: no walking while on the trident, hop animation; R fish on ground after cleanse or death.
- [x] **Passive — Nimble Fighter (`FizzPassive`):** Ghosted + `4/6/8/10/12/14` flat physical AA reduction (levels 1/4/7/10/13/16). Accurate.
- [x] **Q — Urchin Strike (`FizzPiercingStrike`):** 550 fixed dash through target, `total AD` (triggers on-hit) + `10/40/70/100/130 + 0.6 AP`. **Bugs:** Applies damage immediately on cast before dash reaches target; no `BreakSpellShields` or `IsWard` guard.
- [x] **W — Seastone Trident (`FizzSeastonePassive`):** Passive DoT `30/40/50/60/70 + 0.35 AP + 4..8% missing HP` over 3s (cap 300 vs non-champions); Active 5s `+10/15/20/25/30 + 0.25 AP` on-hit + 3s Grievous Wounds. **Bugs:** `FizzSeastoneDot` ticks every 0.5s after `OnActivate` over 3s -> skips expiry tick, dealing only **5/6 ticks** (~83% dmg); `CharScriptFizz.OnHitUnit` doesn't guard `IsWard`; `FizzSeastoneActive.BonusOnHit` property (`FizzSpells.cs:387`) is unused dead code.
- [x] **E — Playful / Trickster (`FizzJump` / `FizzJumpTwo`):** `70/120/170/220/270 + 0.75 AP`, 40..60% slow 2s on E1 slam (330f), smaller slam (270f, no slow) on E2. **Bugs:** `FizzJump.OnActivate` sets `SetInvulnerable(owner, true)` (`FizzSpells.cs:493`) — blocks pre-existing DoTs/Ignite (4.20 Fizz is untargetable, not invulnerable); `FizzJumpTwo` calls `MarkRecasted` + `SpellBuffRemove(FizzJump)` immediately (`FizzSpells.cs:216`), restoring targetability and putting E on full CD **before** the second hop lands; `FizzJumpTwo` timer still slams if CC'd mid-hop; `FizzJump.Recasted` is a static `HashSet<uint>` (`FizzSpells.cs:468`); `FizzJump.OnDeactivate` unconditionally calls `SetCanAttack(owner, true)`; no `IsWard` guard on E1/E2. Note: `FizzJumpTwo` intentionally hardcodes `baseDmg` (`FizzSpells.cs:206`) because `FizzJumpTwo.ini` has stale `85/125/165/205/245`.
- [x] **R — Chum the Waters (`FizzMarinerDoom` / `FizzMarinerDoomMissile`):** `200/325/450 + 1.0 AP`, 50/60/70% slow 1.5s, 1.5s delay, 350f radius. **Bugs:** Shared `private bool attached;` (`FizzSpells.cs:288`) on `SpellScript`; `TargetExecute` lacks explicit `target.Team != owner.Team` guard; `FizzMarinerDoomGround` (`FizzSpells.cs:595`) sits on Fizz himself, so **Fizz dying detonates the ground fish early**; `FizzMarinerDoomBomb.OnDeactivate` detonates immediately if the attached champ **dies or QSS-cleanses** (in 4.20 QSS drops the fish on the ground); `FizzMarinerDoomKnockup` unconditionally clears `SetStunned(owner, false)` (`FizzSpells.cs:699`); no `IsWard` guard in `DetonateShark`.
- **Extras / Cross-Cutting:** `FizzPassive` and `FizzTrickSlam` are clean empty slot placeholders.
- **Pending To-Do:**
  - [x] Remove `SetInvulnerable(owner, true)` from `FizzJump` (`FizzSpells.cs:493`); keep untargetability until `FizzJumpTwo` finishes its hop.
  - [x] Host `FizzMarinerDoomGround` on a hidden invulnerable dummy minion instead of Fizz, and handle QSS/death on `FizzMarinerDoomBomb` by dropping the fish rather than instant-detonating.
  - [ ] Move `FizzMarinerDoomMissile.attached` (`FizzSpells.cs:288`) and `FizzJump.Recasted` (`FizzSpells.cs:468`) off shared/static state.
  - [x] Fix `FizzSeastoneDot` to deal all 6 ticks over 3s, stop `FizzMarinerDoomKnockup`/`FizzJump` from clearing overlapping CC, and add `IsWard` guards across Q/W/E/R.

---

### [ ] Galio (`Galio`)

- **Files:** 1 file, ~604 lines (`Characters/Galio`)
- **Overview:** Patch 4.20 numbers match `.ini` (with Q radius padded 200 -> 230). Real bugs center on E (`RighteousGust`) spawning an unthrottled flood of non-invulnerable `TestCube` minions, relying on `GetChampionBySkinName` and dummy `OnSpellHit` (with no `TargetExecute` on the missile!), plus W/R ward and taunt-duration edge cases.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `a53871d8`.
  - Still open: R: a spell shield blocks the taunt, not the final blast; Dying during R leaves R without a cooldown (engine, every channelled spell).
  - Play-test: (1) E: the wind path appears after the gust and speeds up allies; (2) R: enemies are taunted and freed when the statue ends or is interrupted; (3) W on an ally, who then takes damage: Galio heals.
  - Check in the game client: E tunnel particles with fewer trail nodes; R statue animation and taunt indicators.
  - Audit claims below that testing or code reading disproved: Q radius 230 is Riot's script value; Q ward gets no damage or slow without a guard; E was not merely unthrottled: it fired no missile at all.
- [x] **Passive — Runic Skin (`GalioRunicSkin`):** 50% total MR -> AP. Minor: `totalMr` is refreshed in `OnUpdateActions()` (`GalioSpells.cs:188,200`), lagging 1 tick behind MR changes in `OnUpdateStats()`.
- [x] **Q — Resolute Smite (`GalioResoluteSmite`):** `80/135/190/245/300 + 0.6 AP`, `24..40%` slow 2.5s. **Minor bugs:** Inflates `.ini` `CastRadius=200` to `Math.Max(..., 230f)` (`GalioSpells.cs:29`); no `IsWard` guard.
- [x] **W — Bulwark (`GalioBulwark`):** `+30/45/60/75/90` Armor & MR (4s), heals Galio `25/40/55/70/85 + 0.3 AP` (-20% multiplicative per hit, min 1f). Verified `OnPreDamage` maps to `ApiEventManager.OnPreTakeDamage` in `CScript.cs`. Minor: no explicit champion/building guard beyond `.ini`.
- [x] **E — Righteous Gust (`GalioRighteousGust` / `GalioRighteousGustMissile`):** `60/105/150/195/240 + 0.5 AP`, `20/28/36/44/52%` haste draft 5s. **Major bugs:**
  1. `OnMissileUpdate` spawns a **`TestCube` minion every update tick with no distance/time throttle**, and with `invulnerable = false, magicImmune = false` (`GalioSpells.cs:116`).
  2. `GalioRighteousGustMissile` has **no `TargetExecute`** — damage relies on `Buffs.GalioRighteousGust.OnSpellHit` (`GalioSpells.cs:351`) on the `TestCubeRender` launcher dummy (`GalioSpells.cs:91`). Needs live verification that missile hits fire the launcher's `BuffScript.OnSpellHit`.
  3. Uses `GetChampionBySkinName("Galio", teamID) ?? attacker` (`GalioSpells.cs:417`) (fragile for mirror/skin setups) and `IsInFront(attacker, unit) && IsBehind(unit, attacker)` (noisy 180° hemispheres).
  4. Hardcodes `hasteByRank` (`GalioSpells.cs:113-114`) instead of reading `owner.Spells.E.Data.Effect2Amount[rank]`.
- [x] **R — Idol of Durand (`GalioIdolOfDurand`):** 2s channel, AoE taunt `550f`, 50% DR, `220/330/440 + 0.6 AP` + 5% per hit (max +40%). Note: detonating on cancel/interrupt matches old 4.20 Galio. **Bugs:** No `IsWard` guard (taunts/damages wards); `OnUpdateActions` applies a full `1.5s` taunt regardless of remaining channel time, and `OnDeactivate` only clears `"Taunt"` within `575f` (`GalioSpells.cs:524`) — enemies pushed outside stay taunted; `hitCount++` (`GalioSpells.cs:555`) counts spell/minion hits even if absorbed by shields (no post-shield > 0 check).
- **Extras / Cross-Cutting:** `TestCubeRender` launcher is visible until `OnActivate` hides it.
- **Pending To-Do:**
  - [x] Throttle `GalioRighteousGustMissile.OnMissileUpdate` trail spawning and set `invulnerable`/`magicImmune` on trail nodes (`GalioSpells.cs:116`).
  - [x] Move E missile damage into `GalioRighteousGustMissile.TargetExecute` (or verify `launcher`'s `OnSpellHit` fires in-game), read haste from `Effect2Amount`, and remove `GetChampionBySkinName` (`GalioSpells.cs:417`).
  - [x] Add `IsWard` guards to Q, E, and R; cap R re-taunt duration to remaining channel time.
  - [ ] Refresh `GalioRunicSkin.totalMr` without a 1-tick lag; check whether Q radius should stay `200` (`.ini`) or `230`.

---

### [ ] Gangplank (`Gangplank`)

- **Files:** 1 file, ~520 lines (`Characters/Gangplank`)
- **Overview:** Complete pre-rework Patch 4.20 kit. **One critical bug:** `Parley` crits deal **4.0x damage (4.5x with IE)** instead of 2.0x (2.5x) because `GetFlatCritDamageMod` returns `CriticalDamage.Total` (`2.0`), not bonus. Other bugs: instant extra passive tick, missing ward/structure guards, and unthrottled dummy-minion churn on R.
- **Status:** Needs fixes (1 critical dmg bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `a2151a81`, `b82a1883`.
  - Play-test: (1) Q a minion for the last hit and gold; (2) Drop R on a fight, including on an enemy with a spell shield; (3) Get stunned, then press W: it frees and heals you.
  - Check in the game client: Q tooltip gold total; R vision, indicator and cannonball visuals.
  - Audit claims below that testing or code reading disproved: P has no extra free tick: it deals exactly 3 ticks; executeImmediately false would lose one; Q crit was 8x, not 4x.
- [x] **Passive — Grog-Soaked Blade (`Scurvy` / `ScurvyStrike`):** `3 + level` magic dmg/s + 7% slow/stack, 3 stacks, 3s. **Bugs:** `ExecutePeriodically(1f, ref lastTimeExecuted, true)` (`GangplankSpells.cs:248`) fires an **instant tick on hit** (+1 extra free tick); uses `DAMAGE_SOURCE_PROC` instead of `DAMAGE_SOURCE_PERIODIC`; no `IsWard` guard.
- [x] **Q — Parrrley (`Parley`):** `20/45/70/95/120 + 1.0 total AD`, `4/5/6/7/8` bonus gold + 50% mana refund on kill. **CRITICAL BUG:** `damage *= 2f + GetFlatCritDamageMod(attacker);` (`GangplankSpells.cs:41`) — since `GetFlatCritDamageMod` returns `CriticalDamage.Total` (`2.0f` base, `2.5f` with IE), crits deal **4.0x (4.5x with IE)** damage instead of **2.0x (2.5x)**! Also sets `hitResult = HitResult.HIT_Critical` with `ignoreDamageCrit: false` (`GangplankSpells.cs:30`) (double-crit risk if engine flags `RESULT_CRITICAL`). **Other bugs:** `Buffs.Parley` removes itself on its very first `OnUpdateActions` (`GangplankSpells.cs:279`); tooltip `@f2@` total gold plundered is never updated; no `IsWard`/building guard.
- [x] **W — Remove Scurvy (`RemoveScurvy`):** Cleanses 12 CC types (properly excludes knockup/knockback, includes suppression) + heals `80/150/220/290/360 + 1.0 AP`. Clean.
- [x] **E — Raise Morale (`RaiseMorale`):** Passive `+8..16 AD` / `+3..7% MS`; Active `+12..40 AD` / `+8..20% MS` self, half for nearby allies in 1300f for 7s. Minor: no clone exclusion on ally loop; passive restored in `CharScript.OnUpdateActions` rather than `OnLevelUpSpell(2)`.
- [x] **R — Cannon Barrage (`CannonBarrage` / `CannonBarrageBall`):** Global 7s, `75/120/165 + 0.2 AP` magic dmg/s, 25% slow, 525f radius. **Bugs:** Wave loop lacks `IsWard` guard; vision bubble lasts `8s` for a `7s` ult (`GangplankSpells.cs:384`); `SetSpell(zoneAi, 0, ExtraSlots, ...)` (`GangplankSpells.cs:408`) spawns visual `TestCube` minions every 0.35s without setting `SetInvulnerable(true)` on `CannonBarrageBall`.
- **Extras / Cross-Cutting:** No static mutable state leaks.
- **Pending To-Do:**
  - [x] **CRITICAL:** Fix `Parley` crit multiplier (`GangplankSpells.cs:41`) to `damage *= GetFlatCritDamageMod(attacker);` and pass `ignoreDamageCrit: true`.
  - [x] Track `@f2@` total gold plundered in `Parley` and add `IsWard`/building guards across passive, Q, and R.
  - [x] Change `ScurvyStrike` (`GangplankSpells.cs:248`) to `executeImmediately: false` and `DAMAGE_SOURCE_PERIODIC`.
  - [x] Align `CannonBarrage` vision bubble (`7f` vs `8f`) and mark `CannonBarrageBall` dummies invulnerable.

---

### [ ] Garen (`Garen`)

- **Files:** 5 files, ~899 lines (`Characters/Garen`: `GarenPassive.cs`, `GarenQ.cs`, `GarenW.cs`, `GarenE.cs`, `GarenR.cs`)
- **Overview:** Patch 4.20 reworked Perseverance and Courage passive match tooltip values closely, and base numbers across Q/W/E/R are accurate. Real bugs: E skips its 6th tick (~17% lost dmg), E starts CD on *end* contradicting its own comment, E crits multiply *base + AD* instead of AD ratio only (verify 4.20), E is slowed by wards, `GarenWPassive` reads combined `Armor.Total`/`MagicResist.Total` (feedback/order risk), `GarenQSilence` unconditionally clears overlapping silences, and `Info` log spam on every cast.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `bac356de`, `3ae1243f`.
  - Still open: E ignores spell shields, as in the Riot script.
  - Play-test: (1) Q: the empowered hit does more damage per rank and silences; (2) E: six spins, can be cancelled, and he can attack again right after.
  - Check in the game client: E spin animation, crit formula against memory of 4.20; Q sword glow.
  - Audit claims below that testing or code reading disproved: E cooldown at spin end matches Riot's script (only the comment was wrong); W passive does not self-compound; IsEpicMonster works for SR dragon and baron; GarenQSilence clobbering already fixed in engine.
- [x] **Passive — Perseverance (`GarenPassive` / `GarenPassiveHeal` / `GarenPassiveCooldown`):** Exact post-4.15/4.20 scaling (`9s/0.4%`, `6s/0.8%`, `4s/2.0%`), lane minions never break, non-epic monsters don't break at 11+. Minor: `IsEpicMonster` (`GarenPassive.cs:73`) uses fragile substring matching on `Model`; `APBonusDamageToTowers` and `GarenRunCycleManager` intentionally omitted (documented).
- [x] **Q — Decisive Strike (`GarenQ` / `GarenQAttack`):** Slow cleanse, flat 35% MS (`1.5..4.5s`), 4.5s empowered AA (`30/55/80/105/130 + 1.4 total AD`) + silence (`1.5..2.5s`). **Bugs:** `GarenQSilence.OnDeactivate` (`GarenQ.cs:142`) unconditionally calls `SetSilenced(owner, false)` — clearing overlapping silences; no `BreakSpellShields` before silence; stale comment "Decaying flat move speed burst" (`GarenQ.cs:96`) contradicts actual flat 35% MS.
- [x] **W — Courage (`GarenW` / `GarenWPassive`):** Passive +20% bonus Armor/MR (wired on `OnLevelUpSpell(1)`); Active 30% DR + 30% tenacity (`2..6s`, hardcoded `ActiveTenacity = 0.30f` at `GarenW.cs:23`). **Major bug:** `GarenWPassive.OnUpdateStats` (`GarenW.cs:146`) computes bonus from `owner.Stats.Armor.Total - baseArmor` (same for MR) — risks self-compounding across repeated stat evaluations and depends on buff evaluation order relative to other Armor/MR buffs. Minor: `shoulderLeft`/`shoulderRight` bind to `boneName: ""` (`GarenW.cs:83,85`).
- [x] **E — Judgment (`GarenE` / `GarenECancel`):** 3s spin, `20/45/70/95/120 + 70..110% total AD`/s, -25% vs lane minions, ghosted, -20% MS while touching minions/monsters. **Bugs:**
  1. `ExecutePeriodically(TickInterval, ref lastTick, false)` (`GarenE.cs:128`) skips the expiry frame (`t=3.0s`) — deals **5 ticks (2.5s) instead of 6 (3.0s)** (~17% missing damage).
  2. Cooldown is applied in `OnDeactivate` (`GarenE.cs:112`), starting when the spin **ends/cancels** instead of at cast time — contradicting its own comments.
  3. Crit roll (`GarenE.cs:158`) multiplies **entire** E damage (base + AD) by `CriticalDamage.Total` (using non-thread-safe `static readonly Random CritRoll` at `GarenE.cs:77`); verify whether Patch 4.20 should crit only the AD bonus portion.
  4. Missing `IsWard` guard: damages wards AND `unit is Minion` (`GarenE.cs:178`) lets **wards slow Garen by 20%**.
  5. `OnDeactivate` unconditionally restores `SetCanAttack(owner, true)` (`GarenE.cs:106`).
- [x] **R — Demacian Justice (`GarenR` / `GarenRPreCast` / `GarenRVOMarker`):** `175/350/525 + missingHP / (3.5/3/2.5)` magic dmg, `BreakSpellShields`. Note: `EffectEmitter` auto-appends `.troy` and reads particle lifetime from `.troy` files (verified in `GameServerLib`), so omitted extensions/lifetimes are valid. Minor: `GarenRPreCast` (`GarenR.cs:119`) duplicates `GarenR` logic and `GarenRVOMarker` (`GarenR.cs:150`) is a no-op stub; no explicit champion/enemy check in `GarenRFx.Execute`.
- **Extras / Cross-Cutting:** `Info` cast log spam across Q/W/E/ECancel/R/RPreCast (`GarenQ.cs:35`, `GarenW.cs:35`, `GarenE.cs:34,57`, `GarenR.cs:101,131`).
- **Pending To-Do:**
  - [x] Fix `GarenE` tick cadence (`GarenE.cs:128`) so all 6 ticks land in 3s, move `SetCooldown` to cast time (or update comment/behavior intentionally), and stop unconditionally clearing `CanAttack`.
  - [ ] Exclude `IsWard` from `GarenE` damage and minion-slow check (`GarenE.cs:178`), and verify Patch 4.20 Judgment crit formula (AD-only vs total).
  - [x] Expose `TotalBonus` on `ResistStat` (or snapshot without self-feedback) for `GarenWPassive` (`GarenW.cs:146`).
  - [x] Replace `GarenQSilence` manual `SetSilenced` (`GarenQ.cs:142`) with `ApplySilence` and add `BreakSpellShields`.
  - [ ] Clean up `Info` log spam, stale `GarenQHaste` comment, and `GarenRPreCast` duplication.

---

### [ ] Gnar (`Gnar`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `150` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Gnar/Spells/` · 5 `ExtraSpells` · 17 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Alt form `GnarBig` exists in `GameClient/DATA/Characters/` — requires Mini + Mega Gnar Q/W/E kits, Rage Gene transformation, and R (`GNAR!`).
- [ ] **Passive — Rage Gene (`GnarPassive`):** Not implemented. While in combat Gnar generates Rage. At maximum Rage his next ability will transform him into Mega Gnar, granting increased survivability and access to new spells.
- [ ] **Q — Boomerang Throw / Boulder Toss (`GnarQ`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `10000`).
- [ ] **W — Hyper / Wallop (`GnarW`):** Not implemented (CD `15/13/11/9/7`, Cost `0/0/0/0/0`, Range `0`).
- [ ] **E — Hop / Crunch (`GnarE`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `25000`).
- [ ] **R — GNAR! (`GnarR`):** Not implemented (CD `0`, Cost `0/0/0`, Range `10000`).
- [ ] **Mega Gnar Form (`GnarBig`):** Not implemented (Mega Q/W/E + Rage transformation + stat scaling).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `GnarBigAttackTower`, `GnarQMissileReturn`, `GnarQMissile`, `GnarBigQMissile`, `GnarR`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Gnar/Spells/`.
  - [ ] Implement `CharScriptGnar` + Passive (`Rage Gene`).
  - [ ] Implement Q (`GnarQ`), W (`GnarW`), E (`GnarE`), and R (`GnarR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Gnar"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Gragas (`Gragas`)

- **Files:** 1 file, ~721 lines (`Characters/Gragas/GragasSpells.cs`)
- **Overview:** Complete Patch 4.5-rework kit using real `GragasQMissile` and `GragasRBoom` ExtraSpells, Q recast toggle swap, fermenting Q scaling, W channel + % max HP empowered AA, E dash collision + 3s refund, and R knockback. Several edge-case bugs in static state cleanup, recast/death race conditions, neutral monster Q scaling, dodge/miss checks, and additive slow stacking.
- **Status:** Needs fixes
- **Progress (2026-12-25): Started, not finished.** Only an uncommitted, untested first edit exists.
- [ ] **Passive — Happy Hour (`GragasPassive`):** Heals 4% max HP on `TriggersSpellCasts` with 8s CD (`GragasSpells.cs:381-409`). **Gap:** Recasting Q before the 0.05s swap to `GragasQToggle` completes still runs `GragasQ` (`TriggersSpellCasts = true`), which can prematurely consume Happy Hour.
- [ ] **Q — Barrel Roll (`GragasQ` / `GragasQToggle` / `GragasQMissile`):** Real missile + 2s ferment up to 150% dmg/slow + 4s auto-detonate (`GragasSpells.cs:20-161, 419-521`); numbers match `GragasQ.ini` (80-240 + 0.6 AP, 30-50% slow, 2s, 11-7s CD started on detonation). **Bugs:**
  - `unit is Champion ? dmg : dmg * 0.7f` (`GragasSpells.cs:487`) reduces damage to **neutral monsters** by 30% (tooltip specifies 70% only to minions).
  - `GragasQSlow` uses additive `IncPercentMovementSpeedMod` (`GragasSpells.cs:519`) instead of `IncPercentMultiplicativeMovementSpeedMod`.
  - Race condition on death/cancel: `GragasQ.InFlight` (`GragasSpells.cs:36`) is never cleared if cast is interrupted before missile launch, locking future Q casts into setting `DetonateOnArrival = true`; if Gragas dies within 0.05s of casting Q, `OnMissileEnd` resets slot 0 to `GragasQ` before the 0.05s swap timer overwrites it with `GragasQToggle` (`GragasSpells.cs:106-114, 140-145`).
  - `baseCd = 12f - rank` (`GragasSpells.cs:499`) hardcodes CD instead of reading `GragasQ.Data.Cooldown[rank]`.
- [ ] **W — Drunken Rage (`GragasW`):** 1s channel grants 2.5s DR (10-18%, skips true dmg — correct for DR) and empowered AA (20-140 + 0.3 AP + 8-12% max HP, 250 monster cap); matches `GragasW.ini` (`GragasSpells.cs:163-204, 523-606`). **Bugs:**
  - `GragasWAttackBuff.OnHitUnit` (`GragasSpells.cs:574-598`) does not check `hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss`, `IsDead(target)`, or wards (`IsWard`), so it consumes/procs on blind/dodge/wards.
  - `GragasWAttack` (ExtraSpell3, `GragasSpells.cs:196-204`) is an empty stub (proc lives in buff).
- [ ] **E — Body Slam (`GragasE`):** 600-unit dash, first-enemy AoE collision (80-280 + 0.6 AP), 150 bump + 1s stun + 3s CD refund (`GragasSpells.cs:206-252, 608-693`); matches `GragasE.ini`. **Bugs:**
  - No `CanCast()` / `GetCanMove(owner)` check (can cast while rooted/snared).
  - `GragasEDash` lacks `OnMoveFailure()`/`OnMoveCancelled()` cleanup; if interrupted by CC, the buff keeps scanning for collision in `OnUpdateActions()` until expiry.
- [ ] **R — Explosive Cask (`GragasR` / `GragasRBoom`):** Real arcing `GragasRBoom` missile, 200-400 + 0.7 AP, 350 radius, 600 knockback + 0.55s stun (`GragasSpells.cs:254-376`); matches `GragasR.ini`. **Bugs:**
  - `GragasR.InFlight` (`GragasSpells.cs:264`) leaks if cast is interrupted before missile launch.
  - `GragasRBoom.OnMissileEnd` (`GragasSpells.cs:344-374`) does not check `StatusFlags.Targetable` or buildings explicitly.
- **Extras / Cross-Cutting:** Static dicts `GragasQ.InFlight`, `GragasR.InFlight`, and `GragasQBarrel.Active` never clear on disconnect/game end.
- **Pending To-Do:**
  - [ ] Fix `GragasQBarrel.Detonate` monster penalty (`GragasSpells.cs:487`) and switch `GragasQSlow` to `IncPercentMultiplicativeMovementSpeedMod` (`GragasSpells.cs:519`).
  - [ ] Fix `GragasQ`/`GragasQToggle` death/cancel race and clear `GragasQ.InFlight` / `GragasR.InFlight` on cancel/disconnect (`GragasSpells.cs:36, 106-114, 140-145, 264`).
  - [ ] Guard `GragasWAttackBuff.OnHitUnit` against dodge/miss/dead/wards (`GragasSpells.cs:574-598`).
  - [ ] Add `GetCanMove(owner)` check to `GragasE.CanCast()` and cleanup `GragasEDash` on move failure/cancel (`GragasSpells.cs:206, 628`).
  - [ ] Read `GragasQ.Data.Cooldown[rank]` instead of hardcoding `12f - rank` (`GragasSpells.cs:499`).

---

### [ ] Graves (`Graves`)

- **Files:** 1 file, ~596 lines (`Characters/Graves/GravesSpells.cs`)
- **Overview:** Patch 4.20 pre-rework kit with True Grit stacks, 3-bullet Buckshot missile cone, timer-simulated Smoke Screen, Quickdraw dash + AS + AA CD refund, and Collateral Damage shell + cone explosion. Contains real bugs in Collateral Damage minion piercing, Smoke Screen missile/stacking/nearsight cleanup, Buckshot hit tracking overwrite, and True Grit trigger ordering.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `23dce0f5`, `e2c29ee1`.
  - Still open: R data is kept per Graves, not per shot; harmless because shots cannot overlap; R goes through minions and stops at the first champion, as in the Riot script; the plan says otherwise.
  - Play-test: (1) W: the canister flies and leaves a smoke cloud; (2) R: shell stops at the first champion and the cone behind is hit; (3) Passive: armor rises slowly in a fight, up to +30.
- [x] **Passive — True Grit (`GravesPassive` / `GravesPassiveGrit`, `CharScriptGraves`):** +1/2/3 Armor & MR per stack (lv 1/7/13), max 10 stacks, 3s dur, 1 stack/s (`GravesSpells.cs:388-421, 535-595`). **Bug:** `CharScriptGraves.OnHitUnit` (`GravesSpells.cs:561`) calls `GrantTrueGritStack()` **before** the `HIT_Dodge`/`HIT_Miss` guard (`GravesSpells.cs:568`), and regardless of `damageSource`, wards, or buildings.
- [x] **Q — Buckshot (`GravesClusterShot` / `GravesClusterShotAttack`):** Fires 3 `ExtraSpell5` missiles (`-17°, 0°, 17°`), 60-200 + 0.8 BonusAD, 40% multi-hit (`GravesSpells.cs:93-176`); matches `GravesClusterShot.ini`. **Bugs:**
  - `GravesKit.BuckshotHits` (`GravesSpells.cs:21, 108`) is overwritten per `owner.NetId` on each cast; overlapping casts reset the earlier cast's hit map, allowing 100% repeat damage.
  - `GravesClusterShotAttack.TargetExecute` (`GravesSpells.cs:152-175`) omits `BreakSpellShields(target)` and ward filtering (`IsWard`).
- [x] **W — Smoke Screen (`GravesSmokeGrenade` / `GravesSmokeGrenadeBoom` / `GravesSmokeGrenadeSlow`):** 60-260 + 0.6 AP, 15-35% slow, 4s nearsight (`GravesSpells.cs:186-247, 423-504`). **Bugs:**
  - Uses a fake `CreateTimer` with **no flying projectile**; `GravesSmokeGrenadeBoom` (ExtraSpell4) is an empty stub (`GravesSpells.cs:240-247`).
  - Clamps range to `900f` (`GravesSpells.cs:204`), while `GravesSmokeGrenade.ini` has `CastRange1..5=950` (scalar `CastRange=900`).
  - Cloud buff `GravesSmokeGrenadeBoom` is placed on `owner` with `BuffAddType.REPLACE_EXISTING` (`GravesSpells.cs:232-233`), so casting a second cloud destroys the first, and Graves dying clears the cloud.
  - `GravesSmokeGrenadeSlow.OnDeactivate` (`GravesSpells.cs:500`) unconditionally calls `SetNearSight(owner, false)`, clearing unrelated nearsight debuffs.
  - Explosion loop omits `BreakSpellShields` and `IsWard` filtering (`GravesSpells.cs:222-230`).
- [x] **E — Quickdraw (`GravesMove` / `GravesMoveSteroid`):** 425 dash, 30-70% AS for 4s, -1s CD per AA (`GravesSpells.cs:249-275, 506-522, 572-580`); matches `GravesMove.ini`. **Minor:** No cast VFX emitted; `CharScriptGraves.OnHitUnit` refunds CD on wards (excludes buildings).
- [x] **R — Collateral Damage (`GravesChargeShot` / `GravesChargeShotShot`):** Fires `ExtraSpell1`, 250-550 + 1.5 BonusAD primary, 200-440 + 1.2 BonusAD 60° cone (`GravesSpells.cs:277-367`); matches `GravesChargeShot.ini`. **Bugs:**
  - `TargetExecute` (`GravesSpells.cs:320-344`) only stops/explodes on `Champion` — it deals full primary damage to **every minion** it passes through instead of stopping/only damaging the first enemy hit as stated in the 4.20 tooltip.
  - Omits `BreakSpellShields` and `IsWard` filtering in both `TargetExecute` and `ExplodeCollateralDamage`.
  - `GravesKit.ChargeDir` / `ChargeExploded` (`GravesSpells.cs:22-23`) are keyed by `owner.NetId` (no cleanup, unsafe on overlapping casts).
- **Extras / Cross-Cutting:** Placeholder/stub comments at `GravesSpells.cs:86, 178, 369` (`GravesPassive`, `GravesClusterShotSoundMissile`, `GravesPassiveShotAttack`, `GravesChargeShotXplode`, `GravesChargeShotFxMissile`, `GravesChargeShotFxMissile2`). Static dicts `BuckshotHits`, `ChargeDir`, `ChargeExploded` never clear.
- **Pending To-Do:**
  - [x] Move `GrantTrueGritStack()` after attack/dodge/miss guards (`GravesSpells.cs:561-570`).
  - [x] Fix `GravesChargeShotShot.TargetExecute` so primary damage applies only to the first enemy hit (not every minion pierced) and add `BreakSpellShields`/ward checks (`GravesSpells.cs:320-344, 62-80`).
  - [x] Replace `GravesSmokeGrenade` timer with real missile VFX, fix range clamp to 950, host cloud on a hidden marker instead of `owner`, and avoid clobbering unrelated nearsight (`GravesSpells.cs:204-234, 500`).
  - [ ] Key `BuckshotHits`/`ChargeDir`/`ChargeExploded` per missile/cast instead of `owner.NetId` and clean up on end (`GravesSpells.cs:21-23`).

---

### [ ] Hecarim (`Hecarim`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `120` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 5 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Warpath (`HecarimPassive`):** Not implemented. Hecarim gains Attack Damage equal to a percentage of his bonus Movement Speed.
- [ ] **Q — Rampage (`HecarimRapidSlash`):** Not implemented.
- [ ] **W — Spirit of Dread (`HecarimW`):** Not implemented.
- [ ] **E — Devastating Charge (`HecarimRamp`):** Not implemented.
- [ ] **R — Onslaught of Shadows (`HecarimUlt`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `HecarimRampAttack`, `HecarimUltCharge`, `HecarimUltMissileGrab`, `HecarimUltMissile`, `HecarimWVFX`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptHecarim` + Passive (`Warpath`).
  - [ ] Implement Q (`HecarimRapidSlash`), W (`HecarimW`), E (`HecarimRamp`), and R (`HecarimUlt`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Hecarim"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Heimerdinger (`Heimerdinger`)

- **Files:** 1 file, ~1026 lines (`Characters/Heimerdinger/HeimerdingerSpells.cs`)
- **Overview:** Patch 3.13-rework kit with Repair Bots passive, 3-charge Turret Kits + normal/Apex turret AI + beams, 5-rocket W / 4-wave R-W, E stun/slow + 3-bounce R-E, and R toggle. Major visual/gameplay gaps: **W rockets and E grenades use completely invisible `TestCube` dummies with no projectile VFX**, monster multi-rocket damage uses minion scaling instead of champion/monster scaling, turrets ignore Heimer's target priority, and `SetPARCostInc` flat `-100/-120/-100` risks negative mana costs.
- **Status:** Has major gaps
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `ef3039fe`, `2806da19`.
  - Play-test: (1) Place three turrets and see them attack what you attack; (2) E stuns in the centre and slows at the edge; (3) R then Q, W or E gives the big version.
  - Check in the game client: Rocket, grenade, turret cannon and beam missile visuals; Turret beams are cast from Heimerdinger extra slots 11/12; Turret models: HeimerTYellow is now H-28G, HeimerTBlue the Apex.
  - Audit claims below that testing or code reading disproved: SetPARCostInc cannot restore mana: the engine clamps cost at 0.
- [x] **Passive — Techmaturgical Repair Bots (`HeimerdingerPassive` / `TechmaturgicalRepairBots`):** Aura granting 15/20/25/30 HP5 (lv 1/6/11/16) to allied champs and Heimer turrets within 1000 range (`HeimerdingerSpells.cs:391-452`). Note: verifies model string `"HeimerTBlue"`/`"HeimerTYellow"`.
- [x] **Q — H-28G Evolution Turret (`HeimerdingerQ` / `HeimerdingerQAmmo` / `HeimerdingerTurretAI`):** 3-turret cap, 1/1/2/2/3 kit capacity (`Effect3Amount`), 24-20s CDR-scaled recharge, beam charge + line damage, 1000-range 8s shutdown (`HeimerdingerSpells.cs:179-256, 454-699`). **Bugs:**
  - `FindTarget` (`HeimerdingerSpells.cs:655-675`) simply picks closest champion > closest minion — **missing** tooltip mechanic to prioritize Heimer's targets and enemies attacking Heimer.
  - Turret cannon and beam fire instant damage with **no projectile/beam VFX** (only hitconfirm `Tar` particle).
  - If `TryConsumeKit` returns false (`HeimerdingerSpells.cs:195-199`), mana is refunded, **but Q still goes on 1s CD and triggers `TriggersSpellCasts = true`**.
  - Turret HP formula (`150 + 25*lvl + 0.5 AP` / Apex `450 + 50*lvl + 0.5 AP`, `HeimerdingerSpells.cs:229-231`) is hardcoded; `GetMaxHealth(turret, MANA)` passes unused `PARType`.
  - No `IsWard`/structure guard in cannon/beam loops (`HeimerdingerSpells.cs:608-643, 687`).
  - Uses hardcoded `0.57f` attack interval.
- [x] **W — Hextech Micro-Rockets (`HeimerdingerW` / `HeimerdingerRocketProjectile` / `HeimerdingerWUltBarrage`):** 5 converging rockets (4 waves on R-W); base/repeat/cap numbers match `HeimerdingerW.ini` / `HeimerdingerR.ini` (`HeimerdingerSpells.cs:49-118, 259-289, 701-876`). **Bugs:**
  - **No missile VFX at all:** spawns 5 (or 20 on R-W) invisible `TestCube` minions (`SetNoRender(rocket, true)`, `HeimerdingerSpells.cs:92-116`).
  - **Wrong monster scaling:** `HeimerdingerRocketProjectile` (`HeimerdingerSpells.cs:799-807`) applies `repeatChampDmg` only to `unit is Champion`; **neutral monsters** fall into `else` and take `repeatMinionDmg` (60% of `firstDmg`) instead of champion/monster repeat damage.
  - Moves via `TeleportToPosition` with uncapped `dt` (`HeimerdingerSpells.cs:773-774`) — lag spikes can tunnel rockets past targets.
  - Omits `IsWard` / `StatusFlags.Targetable` guards (`HeimerdingerSpells.cs:776`).
- [x] **E — CH-2 Electron Storm Grenade (`HeimerdingerE` / `HeimerdingerEGrenadeFlight`):** Center stun (1.25s) + outer slow (35%, 80% on R-E) + 3 bounces on R-E (`HeimerdingerSpells.cs:120-162, 291-345, 878-950`). **Bugs:**
  - **No flying grenade VFX:** uses invisible `TestCube` dummy (`HeimerdingerSpells.cs:325-343`) and only spawns `Heimerdinger_Base_E_Tar.troy` on impact.
  - `HeimerdingerEGrenadeFlight.OnDeactivate` (`HeimerdingerSpells.cs:894`) spawns the next bounce even if deactivated early (`!expired`).
  - Hardcodes R-E base damage `(150/200/250)` instead of reading `rData.Effect10Amount[rRank]` (`HeimerdingerSpells.cs:126-127`, values match).
  - Omits `IsWard` filtering in `DetonateGrenade`.
- [x] **R — UPGRADE!!! (`HeimerdingerR`):** Toggle buff empowering next Q/W/E, 3s CD on cancel, full CD (`100/85/70` * CDR) on spell consumption (`HeimerdingerSpells.cs:347-372, 952-1010`). **Bug:** `SetPARCostInc` applies flat `-100/-120/-100` (`HeimerdingerSpells.cs:988-990`); since Q costs 20 and E costs 85, if the engine doesn't clamp effective mana cost to `>= 0`, casting R-Q/R-E/low-rank R-W **could restore mana**.
- **Extras / Cross-Cutting:** 13 clean local dummy/ExtraSpell stubs overriding CBProject fallbacks (`HeimerdingerSpells.cs:374-386`). Static dicts `HeimerdingerKit.ActiveTurrets`, `HeimerdingerQAmmo.Instances`, and `HeimerdingerR.Instances` never clear on game end/reset (`HeimerdingerSpells.cs:17, 433, 965`).
- **Pending To-Do:**
  - [x] Add visible missile/projectile VFX (or real missiles) for W rockets, E grenades/bounces, and Q turret cannon/beam (`HeimerdingerSpells.cs:92-116, 325-343, 608-699`).
  - [x] Fix W repeat damage branch to include neutral monsters alongside champions (`HeimerdingerSpells.cs:799-807`), and clamp `dt` in `HeimerdingerRocketProjectile` (`HeimerdingerSpells.cs:770`).
  - [x] Clamp `SetPARCostInc` per-slot to exact `-spell.Data.ManaCost[rank]` in `HeimerdingerR.OnActivate` (`HeimerdingerSpells.cs:988-990`).
  - [ ] Prevent Q from consuming its 1s CD / triggering `TriggersSpellCasts` when 0 kits remain, and implement turret target prioritization (`HeimerdingerSpells.cs:195-199, 655-675`).
  - [x] Guard `HeimerdingerEGrenadeFlight.OnDeactivate` with `if (expired)` before spawning bounces (`HeimerdingerSpells.cs:894`), and add `IsWard` checks across Q/W/E.

---

### [ ] Irelia (`Irelia`)

- **Files:** 1 file, ~487 lines (`Characters/Irelia/IreliaSpells.cs`)
- **Overview:** Clean, compact port of Patch 4.20 Irelia (Ionian Fervor, Bladesurge reset/refund, Hiten Style passive/active, Equilibrium Strike stun/slow, 4-charge Transcendent Blades). Real bugs around Q failing to track moving targets, W missing dodge/miss & structure guards, R healing on pre-mitigation damage & missing structure/ward guards, and E range discrepancy in INI.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Ionian Fervor (`IreliaIonianDuelist`):** 10%/25%/40% tenacity for 1/2/3+ enemy champions within 1400 range (`IreliaSpells.cs:424-447`). **Note:** `Irelia.ini` has a stray `Passive1LuaName=Voracity`, bypassed because `CharScriptIrelia` manually adds `IreliaIonianDuelist`.
- [ ] **Q — Bladesurge (`IreliaGatotsu` / `IreliaGatotsuDash`):** 20-140 + 1.0 TotalAD physical damage (`DAMAGE_SOURCE_ATTACK` for on-hits), resets CD and refunds 35 mana on kill (`IreliaSpells.cs:37-64, 185-251`); matches `IreliaGatotsu.ini`. **Bugs:**
  - `StopShort` destination is captured once at cast time (`IreliaSpells.cs:52`). If the victim moves >125 units beyond collision radii before landing, `OnMoveSuccess` skips `Payoff` and Q deals **zero damage** (`IreliaSpells.cs:225-231`).
  - Missing `BreakSpellShields(victim)` in `Payoff`.
- [ ] **W — Hiten Style (`IreliaHitenStyle` / `IreliaHitenStyleCharged`):** Passive 5-13 heal on-hit, active 6s doubled heal + 15-75 true damage (`IreliaSpells.cs:66-84, 253-336`); matches `IreliaHitenStyle.ini`. **Bugs:**
  - Neither passive nor active `OnHitUnit` checks `hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss`.
  - Passive `IreliaHitenStyle.OnHitUnit` (`IreliaSpells.cs:276-285`) heals on **turrets/buildings/wards**; active `IreliaHitenStyleCharged.OnHitUnit` (`IreliaSpells.cs:324-335`) skips `BaseTurret` for true damage **only**, so it still applies true damage to **inhibitors/nexus (`ObjBuilding`)** and still **heals** on turrets/buildings.
- [x] **E — Equilibrium Strike (`IreliaEquilibriumStrike` / `IreliaEquilibriumStrikeSlow`):** 80-280 + 0.5 AP, 1-2s stun if `target HP% >= owner HP%`, else 60% slow (`IreliaSpells.cs:86-112, 338-358`); matches `IreliaEquilibriumStrike.ini` (**note:** `.ini` has scalar `CastRange=425` and `CastRange1..5=325`). **Minor:** No `IsDead(target)` or `BreakSpellShields(target)` guard.
- [ ] **R — Transcendent Blades (`IreliaTranscendentBlades` / `IreliaTranscendentBladesSpell`):** 4-charge fling (`ExtraSpell1`, 70/60/50s CD, 80-160 + 0.5 AP + 0.7 BonusAD), 25% champ / 10% non-champ heal (`IreliaSpells.cs:114-180, 360-422`); matches `IreliaTranscendentBlades.ini`. **Bugs:**
  - `IreliaTranscendentBladesSpell.TargetExecute` (`IreliaSpells.cs:167-180`) computes heal from **pre-mitigation `damage`** instead of post-mitigation damage dealt.
  - No guard against `BaseTurret`, `ObjBuilding`, `IsWard`, or `BreakSpellShields` in `TargetExecute`.
- **Extras / Cross-Cutting:** `SetPARCostInc(irelia, 3, ..., -100f, MANA)` matches `ManaCost1..3=100` cleanly. `IreliaTranscendentBlades.OnDeactivate` puts R on CD via a `0.1f` timer (`IreliaSpells.cs:401-405`).
- **Pending To-Do:**
  - [ ] Add `HIT_Dodge`/`HIT_Miss` and `BaseTurret`/`ObjBuilding`/`IsWard` guards to `IreliaHitenStyle` and `IreliaHitenStyleCharged` (`IreliaSpells.cs:276-285, 324-335`).
  - [ ] Make `IreliaTranscendentBladesSpell` heal from post-mitigation damage dealt, skip buildings/wards, and call `BreakSpellShields` (`IreliaSpells.cs:167-180`).
  - [ ] Track/re-evaluate `IreliaGatotsuDash` target position or verify dash tracking behavior when target moves >125 units (`IreliaSpells.cs:52, 225-231`); add `BreakSpellShields`.
  - [ ] Confirm which `CastRange` (`425` vs `325`) the engine loads from `IreliaEquilibriumStrike.ini`.

---

### [ ] Janna (`Janna`)

- **Files:** 1 file, ~657 lines (`Characters/Janna/JannaSpells.cs`)
- **Overview:** Solid Patch 4.20 kit (4.17+ Tailwind aura, charging Howling Gale, Zephyr passive/active, turret-capable Eye of the Storm, Monsoon knockback + channel heal). Main issues are unconditional CC-flag resets on knockup/knockback expiry, Eye of the Storm ignoring true damage, Monsoon firing an extra heal tick on activation, and minor static dict/guard hygiene.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Tailwind (`TailwindSelf` / `Tailwind`):** +5% MS aura to nearby allied champs within 1000 range, excluding self (`JannaSpells.cs:204-243`). Matches Patch 4.17–4.20.
- [ ] **Q — Howling Gale (`HowlingGale` / `HowlingGaleSpell` / `JannaKnockup`):** Charges up to 3s, 60-160 (+0.35 AP) + 15-35 (+0.10 AP)/s, 0.5 + 0.25/s knockup, 1100 * (1 + 0.20/s) range via `ExtraSpell1` (`JannaSpells.cs:35-115, 245-351`); matches `HowlingGale.ini`. **Bugs:**
  - `JannaKnockup.OnDeactivate` (`JannaSpells.cs:339-344`) unconditionally sets `SetCanAttack/CanCast/CanMove(owner, true)`, potentially breaking overlapping CC.
  - `JannaKit.ActiveGale` (`JannaSpells.cs:27`) is a static dict keyed by `owner.NetId`, never cleared on disconnect/end.
  - `HowlingGaleSpell.TargetExecute` (`JannaSpells.cs:89`) skips buildings but not wards (`IsWard`).
- [x] **W — Zephyr (`SowTheWind` / `SowTheWindSlow`):** Passive ghost + 4-12% (+0.02%/AP) MS while off CD; active 60-280 + 0.5 AP, 24-40% (+0.06%/AP, cap 80%) slow for 3s (`JannaSpells.cs:117-148, 353-411`); matches `SowTheWind.ini`. **Minor:** No `BreakSpellShields` or `IsDead` check in `TargetExecute`.
- [ ] **E — Eye of the Storm (`EyeOfTheStorm`):** 80-240 + 0.7 AP shield, 14-50 + 0.1 AP bonus AD for 5s, works on allied champions and turrets (`JannaSpells.cs:150-175, 413-485`); matches `EyeOfTheStorm.ini`. **Bug:** `OnPreDamage` (`JannaSpells.cs:467`) skips `DAMAGE_TYPE_TRUE` (shields in LoL absorb true damage).
- [ ] **R — Monsoon (`ReapTheWhirlwind` / `JannaMonsoonKnockback`):** 725 knockback + 3s channel healing 100-200 + 0.6 AP HP/s (`JannaSpells.cs:177-201, 487-617`); matches `ReapTheWhirlwind.ini`. **Bugs:**
  - `OnActivate()` calls `HealAllies(ai)` immediately (`JannaSpells.cs:548`) plus periodic 0.5s ticks (`JannaSpells.cs:559`), producing up to **7 ticks** (3.5s of healing) over a 3.0s channel.
  - `JannaMonsoonKnockback.OnDeactivate` (`JannaSpells.cs:604-609`) unconditionally restores `CanAttack`/`CanCast`/`CanMove`.
  - Knockback loop lacks `IsWard`/`StatusFlags.Targetable` guards (`JannaSpells.cs:524-545`).
- **Extras / Cross-Cutting:** `CharScriptJanna.OnUpdateActions` polls W cooldown every 0.25s to toggle passive buff. Minor unused `MANA` arg in `GetHealthPercent` (`JannaSpells.cs:567`).
- **Pending To-Do:**
  - [ ] Replace 4-arg `RemoveShield(owner, shieldHealth, true, true)` (`JannaSpells.cs:466`), which wipes **all** physical+magical shields on the target (`Functions.cs:2027-2034`).
  - [ ] Let `EyeOfTheStorm.OnPreDamage` absorb `DAMAGE_TYPE_TRUE` (`JannaSpells.cs:467`).
  - [ ] Stop `JannaKnockup` / `JannaMonsoonKnockback` from unconditionally clearing `CanAttack`/`CanCast`/`CanMove` when other CC remains (`JannaSpells.cs:339-344, 604-609`).
  - [ ] Fix `ReapTheWhirlwind` tick count (7 vs 6 ticks for 3s channel, `JannaSpells.cs:548-563`) and clear `JannaKit.ActiveGale` on end/disconnect.
  - [ ] Add `IsWard` checks on Q/R and `BreakSpellShields`/dead check on W.

---

### [ ] Jarvan IV (`JarvanIV`)

- **Files:** 1 file, ~863 lines (`Characters/JarvanIV/JarvanIVSpells.cs`)
- **Overview:** Full Patch 4.20 kit (Martial Cadence, Dragon Strike + E-Q knockup, Golden Aegis, Demacian Standard passive/flag, Cataclysm leap + arena wall + recast collapse). Notable bugs in Cataclysm recast (`TargetExecute` vs `TargetingType.Self`), Cataclysm cooldown timing, unconditional damage on flashed ult targets, shield ignoring true damage, and Martial Cadence dodge/miss/crit handling.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `14708b64`, `7d3cc312`.
  - Still open: E-Q: after a shield blocks the Q damage, the knock-up of the same cast still lands 0.1 s later; 4.20 behaviour unverified; CanCast is off for the whole leap, so W also waits.
  - Play-test: (1) Press R and spam Q while flying: the arena must form around the target.
  - Check in the game client: Cataclysm recast button (Self targeting) and cooldown display; E-Q dash animation.
  - Audit claims below that testing or code reading disproved: Martial Cadence cannot crit (it crits, engine applies it; dodge/miss damage already zeroed); Recast collapse risk: Self cast reaches TargetExecute and works.
- [x] **Passive — Martial Cadence (`JarvanIVMartialCadence` / `JarvanIVMartialCadenceAttack` / `JarvanIVMartialCadenceCheck`):** +10% target current HP physical (max 400), 10/8/6s per-target CD at lv 1/7/13 (`JarvanIVSpells.cs:24-30, 50-81, 845-862`). **Bugs:**
  - `JarvanIVMartialCadenceAttack.TargetExecute` (`JarvanIVSpells.cs:60-80`) omits `HIT_Dodge`/`HIT_Miss` and `IsDead(target)` checks.
  - Base hit uses `ApplyDamage(..., GetTotalAttackDamage(owner), ...)` manually without passing crit state (cannot crit).
- [x] **Q — Dragon Strike (`JarvanIVDragonStrike` / `JarvanIVDragonStrikeDebuff` / `JarvanIVDragonStrikeDash`):** 70-250 + 1.2 BonusAD, 10-26% armor shred (3s), E-Q dash + 0.75s knockup (`JarvanIVSpells.cs:83-138, 336-411`); matches `JarvanIVDragonStrike.ini`. **Bugs:**
  - `GetUnitsInRectangle` (`Functions.CS.cs:215`) is explicitly noted as `//TODO ... very approximate`.
  - **Verify in-game:** Demacian Standard flag is spawned with `isTargetable = false` / `SetTargetable(owner, false)` (`JarvanIVSpells.cs:554, 581`); verify `GetUnitsInRectangle` includes untargetable minions so the E-Q combo actually triggers.
  - `JarvanIVKnockup.OnDeactivate` (`JarvanIVSpells.cs:395-400`) unconditionally resets `CanAttack`/`CanCast`/`CanMove`.
- [x] **W — Golden Aegis (`JarvanIVGoldenAegis` / `JarvanIVGoldenAegisSlow`):** 50-210 + 20-60/champ shield (5s), 15-35% slow (2s) (`JarvanIVSpells.cs:140-182, 413-490`); matches `JarvanIVGoldenAegis.ini`. **Bugs:**
  - `OnPreDamage` (`JarvanIVGoldenAegis`, `JarvanIVSpells.cs:454`) skips `DAMAGE_TYPE_TRUE`.
  - Area loop (`JarvanIVSpells.cs:159`) does not exclude wards (`IsWard`).
- [x] **E — Demacian Standard (`JarvanIVDemacianStandard` + `Passive`/`Delay`/`Buff`):** Passive +10-22% AS & +10-22 Armor; active 60-240 + 0.8 AP, 8s flag aura within 1000 range (`JarvanIVSpells.cs:184-217, 492-637`); matches `JarvanIVDemacianStandard.ini` except damage radius is `200f` vs INI `CastRadius=175`. **Minor:** Hard cast `(Champion)attacker` (`JarvanIVSpells.cs:553`), missing `IsDead`/`IsWard` guards in delay AoE (`JarvanIVSpells.cs:532`).
- [x] **R — Cataclysm (`JarvanIVCataclysm` / `JarvanIVCataclysmAttack` / `JarvanIVWallPush`):** Leap + 200-450 + 1.5 BonusAD to `ultTarget` + 12-segment impassable ring (3.5s) (`JarvanIVSpells.cs:219-260, 639-826`). **Bugs:**
  - **Recast collapse risk:** `OnActivate` changes targeting to `TargetingType.Self` (`JarvanIVSpells.cs:703`), but recast handling is in `TargetExecute` (`JarvanIVSpells.cs:239-243`) with no `SelfExecute` override — **needs in-client verification** that self-cast routes to `TargetExecute`.
  - **Delayed CD:** `OnDeactivate` (`JarvanIVSpells.cs:806`) starts the 120/105/90s CD when the wall **collapses** (up to 3.5s late) instead of on cast.
  - **No landing distance check:** `TriggerImpact` (`JarvanIVSpells.cs:722-728`) damages `ultTarget` unconditionally even if they flashed/dashed away mid-leap.
  - `JarvanIVUnstoppable.OnAllowAdd` (`JarvanIVSpells.cs:650-656`) omits `KNOCKUP` and `KNOCKBACK`.
  - `JarvanIVCataclysmAttack` (ExtraSpell2) is an empty stub.
- **Extras / Cross-Cutting:** `SetPARCostInc` handles recast mana cost cleanly assuming `OnDeactivate` always runs. Sloppy unused `MANA` param on `GetHealth` (`JarvanIVSpells.cs:69`).
- **Pending To-Do:**
  - [x] Replace 4-arg `RemoveShield(owner, shieldHealth, true, true)` (`JarvanIVSpells.cs:437`), which wipes **all** physical+magical shields on Jarvan IV (`Functions.cs:2027-2034`).
  - [x] Verify E-Q combo finds the untargetable flag in `GetUnitsInRectangle` and verify R recast collapses the wall under `TargetingType.Self` (`JarvanIVSpells.cs:120, 239-243, 703`).
  - [x] Move Cataclysm CD start to cast/impact instead of wall collapse (`JarvanIVSpells.cs:806`), and add a range check before damaging `ultTarget` (`JarvanIVSpells.cs:722-728`).
  - [x] Guard `JarvanIVMartialCadenceAttack` against dodge/miss/dead and preserve crits (`JarvanIVSpells.cs:60-80`).
  - [x] Let `JarvanIVGoldenAegis` absorb true damage (`JarvanIVSpells.cs:454`), add `KNOCKUP`/`KNOCKBACK` to `JarvanIVUnstoppable` (`JarvanIVSpells.cs:650`), and avoid clobbering CC in `JarvanIVKnockup.OnDeactivate` (`JarvanIVSpells.cs:395`).

---

### [ ] Jax (`Jax`)

- **Files:** 1 file, ~662 lines (`Characters/Jax/JaxSpells.cs`)
- **Overview:** Patch 4.20 kit with Relentless Assault AS stacks + R 3rd-hit passive, Leap Strike arc, Empower reset, Counter Strike dodge/AoE DR/recast stun, and Grandmaster's Might resistances. Notable bugs: Counter Strike dodges turret/non-champion `DAMAGE_SOURCE_ATTACK` hits, Empower is consumed on/damages turrets, Leap Strike hits globally without tracking/spellshield break, Counter Strike recast triggers `TriggersSpellCasts`, and two unused ExtraSpells deal `BaseAD` instead of `TotalAD`.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `150b851a`, `aae7c580`.
  - Still open: Counter Strike still dodges turret shots (engine: Spell.cs GetHitResultForTarget rolls dodge for turrets).
  - Play-test: (1) Press E, wait 1 second, press E again with almost no mana: the stun must go off and cost nothing; (2) Leap with Q and press Ravenous Hydra in the air: he must land on the target with both damages; (3) Leap into an enemy knock-up: no Q damage, and Empower (W) stays ready.
  - Check in the game client: Q leap animation and a CC-broken leap; E pop animation.
  - Audit claims below that testing or code reading disproved: JaxEmpowerAttack/JaxRelentlessAttack BaseAD does not drop bonus AD (physicalDamageRatio=1 adds it); Q dealing damage regardless of distance matches the original converted script (hits on arrival).
- [x] **Passive — Relentless Assault (`JaxPassive` / `JaxRelentlessAssaultAS`):** +4/6/8/10/12/14% AS/stack (lv 1/4/7/10/13/16), max 6 stacks, 2.5s dur (`JaxSpells.cs:474-490, 549-648`). Matches Patch 4.20.
- [x] **Q — Leap Strike (`JaxLeapStrike` / `JaxLeapStrikeAttack`):** 70-230 + 1.0 BonusAD + 0.6 AP physical (`JaxSpells.cs:10-46, 251-340`); matches `JaxLeapStrike.ini`. **Bugs:**
  - Arc destination `leapTarget.Position3D` is fixed at cast time, there is no `OnMoveFailure()` handler, and `Land()` (`JaxSpells.cs:306-339`) deals damage **regardless of distance** even if the target flashed away mid-leap.
  - `Land()` omits `BreakSpellShields(leapTarget)` (though unused `JaxLeapStrikeAttack` calls it).
  - Does not guard against damaging buildings if targeted.
- [x] **W — Empower (`JaxEmpowerTwo` / `JaxEmpowerAttack`):** 40-180 + 0.6 AP magic on next AA or Q (`JaxSpells.cs:48-63, 342-391`); matches `JaxEmpowerTwo.ini`. **Bugs:**
  - `Buffs.JaxEmpowerTwo.OnHitUnit` (`JaxSpells.cs:374-390`) has **no `BaseTurret` / `ObjBuilding` / `IsWard` guard**, so Empower deals bonus magic damage to turrets/structures and is consumed on them.
  - Unused `JaxEmpowerAttack.TargetExecute` (`JaxSpells.cs:200-214`) deals `GetBaseAttackDamage(owner)` instead of `GetTotalAttackDamage(owner)`.
- [x] **E — Counter Strike (`JaxCounterStrike` / `JaxCounterStrikeAttack`):** 2s dodge + 25% AoE DR, recast after 1s, 1s stun, (50-150 + 0.5 BonusAD) * (1 + min(100%, 20% * dodges)) in 375 radius (`JaxSpells.cs:65-123, 393-472`); matches `JaxCounterStrike.ini`. **Bugs:**
  - `OnPreDamage` (`JaxSpells.cs:446-457`) zeroes **all** `DAMAGE_SOURCE_ATTACK` damage with no attacker check — **can dodge turret shots** (no attacker parameter in `OnPreDamage`).
  - `JaxCounterStrikeAttack.MetaData` has `TriggersSpellCasts = true` (`JaxSpells.cs:95`), double-firing Spellblade/Tear when E pops.
  - `JaxCounterStrikeAttack.SelfExecute` (`JaxSpells.cs:110-120`) omits `BreakSpellShields`, `IsWard`, and `StatusFlags.Targetable` guards.
  - `lastDodgeMs` deduplication (`JaxSpells.cs:465`) drops simultaneous dodges occurring in the same millisecond.
  - `PendingDodgesByNetId` (`JaxSpells.cs:395`) can hold a stale entry if Jax dies before `SpellCast` runs (until next E).
- [x] **R — Grandmaster's Might (`JaxRelentlessAssault` / `JaxRelentlessAssaultSpeed` / `JaxRelentlessAttack`):** Passive 3rd hit 100-220 + 0.7 AP (lives on `JaxPassive.OnHitUnit`); active 25/35/45 + 0.3 BonusAD Armor & 0.2 AP MR for 8s (`JaxSpells.cs:125-140, 217-246, 492-547, 623-647`); matches `JaxRelentlessAssault.ini`. **Bugs:**
  - `JaxPassive.OnHitUnit` skips `BaseTurret` but **not `ObjBuilding` or wards** (3rd hit procs on wards/inhibitors/nexus).
  - Unused `JaxRelentlessAttack.TargetExecute` (`JaxSpells.cs:231`) deals `GetBaseAttackDamage(owner)` instead of `GetTotalAttackDamage(owner)`.
  - `JaxRelentlessAssaultSpeed.OnActivate` snapshots Armor/MR at cast time (`JaxSpells.cs:500-508`).
- **Extras / Cross-Cutting:** Comments noting CBProject fallback overrides at `JaxSpells.cs:150, 217`. Dead/unused `JaxLeapStrikeAttack`, `JaxEmpowerAttack`, `JaxRelentlessAttack`, and `Buffs.JaxRelentlessAttack`.
- **Pending To-Do:**
  - [x] Prevent `JaxEmpowerTwo.OnHitUnit` from firing/consuming on `BaseTurret`/`ObjBuilding`/`IsWard` (`JaxSpells.cs:374-390`).
  - [ ] Fix `JaxCounterStrike`: set `TriggersSpellCasts = false` on `JaxCounterStrikeAttack` (`JaxSpells.cs:95`), avoid dodging turret attacks (`JaxSpells.cs:446-457`), and add `BreakSpellShields`/ward/targetable guards (`JaxSpells.cs:110-120`).
  - [x] Add `OnMoveFailure`, distance guard, and `BreakSpellShields` to `Buffs.JaxLeapStrike` (`JaxSpells.cs:306-339`).
  - [x] Guard `JaxPassive` 3rd-hit proc against `ObjBuilding`/`IsWard` (`JaxSpells.cs:623`), and fix `GetBaseAttackDamage` -> `GetTotalAttackDamage` in `JaxEmpowerAttack`/`JaxRelentlessAttack` (`JaxSpells.cs:200-246`) or delete dead code.

---

### [ ] Jayce (`Jayce`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `126` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Jayce/Spells/` · 5 `ExtraSpells` · 9 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Shares R stance swap (`Mercury Cannon` / `Mercury Hammer`) — requires 6 basic abilities (Cannon Q/W/E + Hammer Q/W/E) plus `JayceShockBlastWallMis` Acceleration Gate interaction.
- [ ] **Passive — Hextech Capacitor (`GarenRecouperate`):** Not implemented. Gains 40 Movement Speed for 1.25 seconds and can move through units each time Transform is cast.
- [ ] **Q — To the Skies! / Shock Blast (`JayceToTheSkies`):** Not implemented (CD `0`, Cost `40/45/50/55/60`, Range `600`).
- [ ] **W — Lightning Field / Hyper Charge (`JayceStaticField`):** Not implemented (CD `8`, Cost `40/40/40/40/40`, Range `350`).
- [ ] **E — Thundering Blow / Acceleration Gate (`JayceThunderingBlow`):** Not implemented (CD `12`, Cost `40/50/60/70/80`, Range `240`).
- [ ] **R — Mercury Cannon / Mercury Hammer (`JayceStanceHtG`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `600`).
- [ ] **Alternate Stance (Mercury Cannon / Hammer):** Not implemented (second Q/W/E set + Acceleration Gate shock-blast empowerment).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `JayceShockBlastMis`, `JayceShockBlastWallMis`, `JaycePassiveMeleeAttack`, `JaycePassiveRangedAttack`, `JayceHyperChargeRangedAttack`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Jayce/Spells/`.
  - [ ] Implement `CharScriptJayce` + Passive (`Hextech Capacitor`).
  - [ ] Implement Q (`JayceToTheSkies`), W (`JayceStaticField`), E (`JayceThunderingBlow`), and R (`JayceStanceHtG`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Jayce"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Jinx (`Jinx`)

- **Files:** 1 file, ~750 lines (`Characters/Jinx/JinxSpells.cs`)
- **Overview:** Patch 4.20 kit with Get Excited! (+175% decaying MS), Switcheroo!, Zap!, Flame Chompers!, and Super Mega Death Rocket!. **Critical bug:** `JinxQAttack` (Fishbones rockets) deals **`GetBaseAttackDamage(owner)` instead of `GetTotalAttackDamage(owner)`**, stripping 100% of bonus AD and crit scaling from every rocket attack. Also leaks two static collections and lacks several spell-shield/ward/CC-clobber guards.
- **Status:** Has major gaps (critical Q damage bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `5d3c0cee`, `e568400e`, `c00df326`.
  - Play-test: (1) Die with rockets on, respawn, attack: the minigun gains attack speed; (2) Zap (W) stops at the first enemy; (3) Get a kill: speed boost.
  - Check in the game client: Zap! and rocket visuals; Flame Chompers dummies (TestCube) not visible; W/E/R wind-up animations.
  - Audit claims below that testing or code reading disproved: Fishbones rockets keep bonus AD and crit (raw 448.9 = 2x224.4); Q toggle cooldown is already enforced (refused at 0.95s); unconditional SetCanMove/SetRevealSpecificUnit are buff-scoped now; W and E already have their wind-up.
- [x] **Passive — Get Excited! (`Jinx_passiveMarker` / `Jinx_passiveKill`, `CharScriptJinx`):** 3s marker on enemy champion, turret, or inhibitor; grants 4s decaying +175% MS (`JinxSpells.cs:654-750`). Matches Patch 4.20 (no AS yet). **Minor:** `OnDealDamage` doesn't check `target.Team != owner.Team`.
- [x] **Q — Switcheroo! (`JinxQ` / `JinxQIcon` / `JinxQRamp` / `JinxQAttack*`):** Toggles Fishbones (`+75-175` range, 20 mana/shot, 110% dmg + 200 splash) and Pow-Pow (3 stacks totaling 30-130% AS, 2.5s) (`JinxSpells.cs:76-144, 287-411`); numbers match `JinxQ.ini`. **Bugs:**
  - **CRITICAL:** `JinxQAttack.TargetExecute` (`JinxSpells.cs:129-137`) applies **`GetBaseAttackDamage(owner)`** instead of `GetTotalAttackDamage(owner)` (and `JinxQCritAttack` inherits it without crit multiplier!), discarding all bonus AD & crits on Fishbones rockets.
  - `JinxQ.OnHitUnit` (`JinxSpells.cs:349-369`) omits `HIT_Dodge`/`HIT_Miss` and `ObjBuilding`/`IsWard` guards; also applies `damageAmount *= 1.1f` to turrets.
  - `JinxQIcon.OnHitUnit` (`JinxSpells.cs:387-395`) omits `HIT_Dodge`/`HIT_Miss` checks.
  - `JinxQ.SelfExecute` (`JinxSpells.cs:103-116`) does not enforce the 0.9s/1s toggle cooldown from tooltip/`JinxQ.ini`.
- [x] **W — Zap! (`JinxW` / `JinxWMissile` / `JinxWSlow` / `JinxWSight`):** Casts `ExtraSpell7`, 10-210 + 1.4 TotalAD, 30-70% slow + reveal for 2s (`JinxSpells.cs:146-185, 413-462`); matches `JinxW.ini`. **Bugs:**
  - Omits `BreakSpellShields(target)` and `BaseTurret`/`ObjBuilding`/`IsWard` guards (`JinxSpells.cs:170-183`).
  - `JinxWSight.OnDeactivate` (`JinxSpells.cs:458-461`) unconditionally calls `SetRevealSpecificUnit(owner, false)`, stripping unrelated reveal debuffs.
- [x] **E — Flame Chompers! (`JinxE` / `JinxEHit` / `JinxEMine*`):** 3 traps (`-200, 0, +200` perpendicular), `ExtraSpell5` throw, 0.75s arm, 1.5s root, 80-300 + 1.0 AP (`JinxSpells.cs:187-241, 464-652`); matches `JinxE.ini`. **Bugs:**
  - `JinxKit.Mines` (`JinxSpells.cs:25`) never removes entries (unbounded memory leak).
  - `JinxEMineSnare.OnDeactivate` (`JinxSpells.cs:596-599`) unconditionally sets `SetCanMove(owner, true)`, breaking overlapping roots/stuns (and duplicates `ApplyRoot`).
  - `JinxEVision.OnDeactivate` (`JinxSpells.cs:629-632`) unconditionally strips `SetRevealSpecificUnit(owner, false)`.
  - `Snare` / `DamageAround` omit `BreakSpellShields`, `ObjBuilding`, and `IsWard` checks (`JinxSpells.cs:530-563`).
  - `FinishMine` passes `""` as lua script name (`JinxSpells.cs:40`).
- [x] **R — Super Mega Death Rocket! (`JinxR`):** 125-225 + 0.5 BonusAD to 250-450 + 1.0 BonusAD (+25-35% missing HP), 1700-unit ramp, 80% splash in 200 radius (`JinxSpells.cs:243-283`); matches `JinxR.ini`. **Bugs:**
  - `JinxR.Popped` (`JinxSpells.cs:245`) never clears missile NetIds (unbounded leak).
  - Omits `BreakSpellShields(target)` and `ObjBuilding`/`IsWard` guards in splash loop (`JinxSpells.cs:274-281`).
- **Extras / Cross-Cutting:** Verify `ExtraSpell` slot indices match `Jinx.ini`: `Extra[2]=JinxQAttack` (OK), `Extra[4]=JinxEHit` (OK), `Extra[6]=JinxWMissile` (OK).
- **Pending To-Do:**
  - [x] **Critical:** Fix `JinxQAttack.TargetExecute` to use `GetTotalAttackDamage(owner)` and handle crits in `JinxQCritAttack` (`JinxSpells.cs:129-144`).
  - [x] Clean up `JinxKit.Mines` on completion (`JinxSpells.cs:25-36`) and prune `JinxR.Popped` (`JinxSpells.cs:245`).
  - [x] Fix `JinxQ`/`JinxQIcon` dodge/miss/turret/building/ward checks (`JinxSpells.cs:349-395`) and enforce toggle CD.
  - [x] Fix unconditional `SetCanMove(true)` / `SetRevealSpecificUnit(false)` in `JinxEMineSnare`, `JinxWSight`, `JinxEVision` (`JinxSpells.cs:458, 596, 629`), and add `BreakSpellShields` + building/ward guards to W/E/R.

---

### [ ] Kalista (`Kalista`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `429` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Kalista/Spells/` · 0 `ExtraSpells` · 51 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. 51 unlisted spell INIs (Oathsworn spear/altar folders `KalistaAltar`/`KalistaSpawn`, Sentinel patrol AI, Rend stack tracking, Martial Poise dash-on-AA).
- [ ] **Passive — Martial Poise (`KalistaPassiveBuff`):** Not implemented. If Kalista enters a movement command while winding up her basic attack or Pierce, she will drive through in that direction when she launches her attack, lunging toward that point.
- [ ] **Q — Pierce (`KalistaMysticShot`):** Not implemented (CD `8`, Cost `50/55/60/65/70`, Range `10000`).
- [ ] **W — Sentinel (`KalistaW`):** Not implemented (CD `30`, Cost `25/25/25/25/25`, Range `25000`).
- [ ] **E — Rend (`KalistaExpungeWrapper`):** Not implemented (CD `0/0/0/0/0`, Cost `35/35/35/35/35`, Range `1000`).
- [ ] **R — Fate's Call (`KalistaRx`):** Not implemented (CD `100`, Cost `100/100/100`, Range `1500`).
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Kalista/Spells/`.
  - [ ] Implement `CharScriptKalista` + Passive (`Martial Poise`).
  - [ ] Implement Q (`KalistaMysticShot`), W (`KalistaW`), E (`KalistaExpungeWrapper`), and R (`KalistaRx`).
  - [ ] Test headless + in-game, then remove `"Kalista"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Karma (`Karma`)

- **Files:** 1 file, ~557 lines (`Characters/Karma/KarmaSpells.cs`)
- **Overview:** Patch 3.5-rework kit (Gathering Fire, Inner Flame / Soulflare, Focused Resolve / Renewal, Inspire / Defiance, Mantra). Numbers match Patch 4.20 INIs, but **Q uses a fake cast-time line scan + timer instead of real `KarmaQMissile`/`KarmaQMissileMantra` missiles**, W does not reveal the tethered target, Q slow is additive instead of multiplicative, and Gathering Fire doesn't guard against dodged/missed AAs.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `6ecf439e`, `11d647ca`.
  - Play-test: (1) R then Q leaves a circle that explodes; (2) W roots the enemy if they stay close for two seconds, and breaks if they run away; (3) R then E shields nearby allies.
  - Check in the game client: Q missile, impact and Soulflare visuals; W True Sight on a stealthed tethered target.
  - Audit claims below that testing or code reading disproved: Missile width in the data is 60 (80 with Mantra); 90 is the LineWidth of KarmaQ, not the missile.
- [x] **Passive — Gathering Fire (`KarmaPassive`):** -2s Mantra CD per spell hit on enemy champions, -1s per AA on enemy champions (`KarmaSpells.cs:251-285`). **Bug:** `OnHitUnit` (`KarmaSpells.cs:274-280`) does not check `hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss` (grants refund on dodge/blind).
- [x] **Q — Inner Flame / Soulflare (`KarmaQ` / `KarmaQSlow` / `KarmaQSoulflareZone`):** 80-260 + 0.6 AP, 25% slow (50% on Mantra + bonus impact & 1.5s zone detonation); matches `KarmaQ.ini` / `KarmaMantra.ini` (`KarmaSpells.cs:39-144, 326-403`). **Bugs:**
  - **No real missile:** `SelfExecute` computes the first-enemy collision **at cast time** (`KarmaSpells.cs:81-97`) and detonates via `CreateTimer` (`KarmaSpells.cs:109`). `KarmaQMissile` and `KarmaQMissileMantra` are empty stubs (`KarmaSpells.cs:245-246`). Targets flashing/dashing away still explode at the old intercept point, and enemies entering the line mid-flight aren't hit.
  - `KarmaQSlow` uses additive `IncPercentMovementSpeedMod` (`KarmaSpells.cs:339`) instead of `IncPercentMultiplicativeMovementSpeedMod`.
  - No `IsWard` guard in line scan or detonation.
  - Line scan uses half-width `70f` (`KarmaSpells.cs:93`) vs `LineWidth=90` in `KarmaQ.ini`.
- [x] **W — Focused Resolve / Renewal (`KarmaSpiritBind`):** 60-260 + 0.6 AP over 3 ticks (0s/1s/2s), 1-2s root if unbroken (1000 break range), Mantra bonus dmg + 20% (+1%/100 AP) missing HP heal on cast and completion (`KarmaSpells.cs:146-184, 405-475`); matches `KarmaSpiritBind.ini` / `KarmaMantra.ini`. **Bug:** Missing **reveal / True Sight** on tethered target (tooltip: "revealing them").
- [x] **E — Inspire / Defiance (`KarmaSolKimShield` / `KarmaShield` / `KarmaSpeed`):** 80-240 + 0.5 AP shield (4s), 40-60% MS (1.5s); Mantra AoE dmg `60-300 + 0.6 AP`, half as shield to nearby allied champs + 60% MS (`KarmaSpells.cs:186-240, 477-527`); matches `KarmaSolKimShield.ini` / `KarmaMantra.ini`. **Minor:** Clean; check `AddShield`/`RemoveShield` handles true damage in engine.
- [x] **R — Mantra (`KarmaMantra`):** 8s buff empowering next Q/W/E, `TriggersSpellCasts = false`, 45/42/39/36s CD (`KarmaSpells.cs:19-37, 287-324`); matches `KarmaMantra.ini`. **Minor:** `ActiveRank` (`KarmaSpells.cs:289`) is a static dict keyed by `owner.NetId`; `REPLACE_EXISTING` recast (if ever possible) can have `OnDeactivate` wipe the new entry depending on ordering.
- **Extras / Cross-Cutting:** Empty ExtraSpell stubs (`KarmaWNonMantra`, `KarmaWMantra`, `KarmaQMissile`, `KarmaQMissileMantra`) at `KarmaSpells.cs:243-246`.
- **Pending To-Do:**
  - [x] Replace `KarmaQ` cast-time scan + timer with real `KarmaQMissile` / `KarmaQMissileMantra` missiles (`KarmaSpells.cs:81-110, 245-246`).
  - [x] Add reveal/True Sight (`SetRevealSpecificUnit` / bubble) to `Buffs.KarmaSpiritBind` (`KarmaSpells.cs:424-451`).
  - [x] Switch `KarmaQSlow` to `IncPercentMultiplicativeMovementSpeedMod` (`KarmaSpells.cs:339`) and add `HIT_Dodge`/`HIT_Miss` guard to `KarmaPassive.OnHitUnit` (`KarmaSpells.cs:274`).
  - [x] Add `IsWard` checks on Q/E AoE and guard `KarmaMantra.ActiveRank` against `REPLACE_EXISTING` race (`KarmaSpells.cs:289, 321`).

---

### [ ] Karthus (`Karthus`)

- **Files:** 1 file, ~637 lines (`Characters/Karthus/KarthusSpells.cs`)
- **Overview:** Complete Patch 4.20 kit with Death Defied zombie state (free casts, 7s, `ForceDead` on expiry), Lay Waste (0.5s delay, 2x isolated), Wall of Pain (decaying slow + 15% MR shred), Defile toggle + passive mana restore on kill, and global Requiem channel. Bugs are mostly missing ward/spell-shield guards, Wall of Pain dying with Karthus, and an instance field `castFx` on `KarthusFallenOne` SpellScript.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Death Defied (`DeathDefied` / `KarthusDeathDefiedBuff`):** 7s untargetable/invulnerable/immobile zombie, all 4 slots `-1000f` mana via `SetPARCostInc`, removes Defile & calls `ForceDead` on expiry (`KarthusSpells.cs:301-380`). Note: `Karthus.ini` has `Passive1LuaName=Death Defied` (space), bypassed because `CharScriptKarthus` adds `Buffs.DeathDefied` manually.
- [ ] **Q — Lay Waste (`KarthusLayWasteA1`):** 0.5s delay, 40-120 + 0.3 AP (2x isolated), 160 radius, 875 range (`KarthusSpells.cs:39-99`); matches `KarthusLayWasteA1.ini`. **Bugs:**
  - Does not filter wards (`IsWard`) — a ward in the blast breaks single-target isolation (`KarthusSpells.cs:77-81`).
  - Missing `BreakSpellShields(unit)`.
- [ ] **W — Wall of Pain (`KarthusWallOfPain` / `KarthusWallOfPainTarget`):** 800-1200 width, 5s wall, 15% MR shred + 40-80% decaying slow over 5s (`KarthusSpells.cs:109-151, 382-502`); matches `KarthusWallOfPain.ini`. **Bugs:**
  - Buff is hosted on `owner` (`BuffType.INTERNAL`, `REPLACE_EXISTING`, `KarthusSpells.cs:148-149`), so Karthus's death clears the wall prematurely (should persist 5s).
  - Omits `IsWard` and `BreakSpellShields` guards (`KarthusSpells.cs:454-462`).
- [ ] **E — Defile (`KarthusDefile`):** Toggle off: 20-48 mana/kill (`CharScriptKarthus.OnKill`); toggle on: 30-78 mana/s for 30-110 + 0.2 AP/s in 550 radius, 0.25s ticks (`KarthusSpells.cs:161-189, 504-578, 616-636`); matches `KarthusDefile.ini`. **Minor:** `Tick` doesn't skip wards (`KarthusSpells.cs:570`); `OnKill` doesn't skip wards/turrets; toggle-on doesn't pre-check minimum mana (brief activate/remove flicker).
- [ ] **R — Requiem (`KarthusFallenOne` / `KarthusFallenOneTarget`):** 3s global channel, 250-550 + 0.6 AP magic dmg to all enemy champions (`KarthusSpells.cs:209-289, 580-601`); matches `KarthusFallenOne.ini`. **Bugs:**
  - `private EffectEmitter? castFx;` (`KarthusSpells.cs:213`) is a mutable instance field on `SpellScript` (collision risk in mirror match if `SpellScript` is shared).
  - Omits `BreakSpellShields(unit)` on impact (`KarthusSpells.cs:258`).
  - Does not check `StatusFlags.Targetable` when placing `KarthusFallenOneTarget` / exploding.
- **Extras / Cross-Cutting:** 5 clean ExtraSpell stubs (`KarthusLayWasteExtra`, `KarthusWallOfPainExtra`, `KarthusFallenOneExtra`, `KarthusDeathDefiedBuff`, `KarthusDefileSoundDummy2`).
- **Pending To-Do:**
  - [ ] Exclude wards (`IsWard`) in `KarthusLayWasteA1` isolation check, `KarthusWallOfPain`, `KarthusDefile.Tick`, and `CharScriptKarthus.OnKill` (`KarthusSpells.cs:77, 454, 570, 616`).
  - [ ] Add `BreakSpellShields` to Q/W/R and check `StatusFlags.Targetable` on R (`KarthusSpells.cs:86, 458, 258`).
  - [ ] Move `KarthusWallOfPain` off `owner` onto a hidden marker so it persists if Karthus dies (`KarthusSpells.cs:148-149`).
  - [ ] Move `KarthusFallenOne.castFx` off the `SpellScript` instance field (e.g. onto a self buff or per-owner map, `KarthusSpells.cs:213`).

---

### [ ] Kassadin (`Kassadin`)

- **Files:** 1 file, ~580 lines (`Characters/Kassadin/KassadinSpells.cs`)
- **Overview:** Patch 4.4-rework kit accurate to Patch 4.20 (Void Stone 15% magic DR + ghost, Null Sphere interrupt + magic shield, Nether Blade AA reset + missing mana restore, 6-charge Force Pulse cone, 700-range stacking Riftwalk with 2^n mana cost). Main bugs: `VoidStone.OnHitUnit` lacks a `damageSource == DAMAGE_SOURCE_ATTACK` guard (and ward guard for W active), `ForcePulse.SelfExecute` lacks a `CanCast()` guard, and `ForcePulseTracker.Instances` isn't cleared on game end.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Void Stone (`VoidStone`):** 15% reduced magic damage + ghosted (`KassadinSpells.cs:202-233`). Also hosts Q shield trigger and W passive/active on-hit. **Bug:** `VoidStone.OnHitUnit` (`KassadinSpells.cs:255-301`) does **not** check `damageSource == DamageSource.DAMAGE_SOURCE_ATTACK` — if `OnHitUnit` fires for spell damage, spells will proc W passive and consume `NetherBladeActive`.
- [x] **Q — Null Sphere (`NullLance` / `NullLanceShield`):** 80-180 + 0.7 AP, interrupts channels (no silence), grants 40-160 + 0.3 AP magic shield for 1.5s on cast (`KassadinSpells.cs:20-52, 240-252, 304-354`); matches `NullLance.ini`. **Note:** `NullLanceShield` correctly absorbs only `DAMAGE_TYPE_MAGICAL`.
- [ ] **W — Nether Blade (`NetherBlade` / `NetherBladeActive`):** AA reset, passive 20 + 0.1 AP on-hit, active 5s buff 40-140 + 0.6 AP + 4-8% missing mana (20-40% vs champs) (`KassadinSpells.cs:54-71, 275-300, 356-369`); matches `NetherBlade.ini`. **Bug:** Missing `IsWard` guard (`KassadinSpells.cs:264` skips `BaseTurret`/`ObjBuilding` only), allowing W active to be wasted on wards.
- [ ] **E — Force Pulse (`ForcePulse` / `ForcePulseTracker` / `ForcePulseSensor` / `ForcePulseSlow`):** 6 charges from `TriggersSpellCasts` within 1800 range, 80° cone (600 range), 80-180 + 0.7 AP, 50-90% slow (1s) (`KassadinSpells.cs:73-135, 371-485`); matches `ForcePulse.ini`. **Bugs:**
  - `ForcePulse` has no `CanCast()` override — if somehow cast with <6 charges, it still consumes 80 mana and goes on CD (`KassadinSpells.cs:83-86`).
  - `ForcePulseTracker.Instances` (`KassadinSpells.cs:381`) never clears on game end if buff isn't deactivated.
  - Cone AoE omits `IsWard` filtering (`KassadinSpells.cs:111-114`).
- [ ] **R — Riftwalk (`RiftWalk`):** 700-range blink (accurate for Patch 4.20), 80-120 + 2% max mana + (40-60 + 1% max mana) * stacks (max 4, 20s), mana cost `75 * 2^stacks` (`KassadinSpells.cs:137-191, 487-557`); matches `RiftWalk.ini`. **Minor:** Omits `IsWard` guard in landing AoE (`KassadinSpells.cs:171-175`).
- **Extras / Cross-Cutting:** `ForcePulseTracker.OnUpdateActions` calls `SealSpellSlot(2, ...)` every tick when `eRank > 0`. Verify `BuffAddType.RENEW_EXISTING` for `ForcePulseSensor` (`KassadinSpells.cs:417`) is per-caster so two Kassadins don't hijack each other's sensors in mirror matches.
- **Pending To-Do:**
  - [ ] Replace 4-arg `RemoveShield(owner, shieldHealth, true, false)` (`KassadinSpells.cs:330`), which wipes **all** magic shields on Kassadin (`Functions.cs:2027-2034`).
  - [ ] Add `if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;` and `IsWard` check to `VoidStone.OnHitUnit` (`KassadinSpells.cs:255-268`).
  - [ ] Add `CanCast()` charge guard to `ForcePulse` (`KassadinSpells.cs:73-86`) and `IsWard` guards on E/R.
  - [ ] Verify `ForcePulseSensor` `RENEW_EXISTING` is per-caster in mirror matches and clean up `ForcePulseTracker.Instances` on end (`KassadinSpells.cs:381, 417`).

---

### [ ] Katarina (`Katarina`)

- **Files:** 6 files, ~764 lines (`Characters/Katarina/{CharScriptKatarina,KatarinaPackage}.cs`, `Spells/Katarina{Q,W,E,R}.cs`)
- **Overview:** Faithful Patch 4.20 kit with Voracity (15s CD refund on kill / 3s assist window), bouncing Bouncing Blades + mark, Sinister Steel + champ haste, Shunpo blink behind + 15% DR, and Death Lotus 10-tick channel + Grievous Wounds. Main bugs: `ActiveQChains` keyed only by `katarina.NetId` (overwritten on Voracity reset while Q is bouncing), `KatarinaR` mutable instance fields on `SpellScript`, inconsistent Q mark damage snapshot vs recompute, unbounded static dictionaries, and missing `BreakSpellShields`/ward guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Voracity (`Voracity`, `CharScriptKatarina.cs` + `KatarinaPackage.cs`):** -15s on Q/W/E/R on champion kill or assist within 3s (`CharScriptKatarina.cs:19-40`, `KatarinaPackage.cs:36-78`). Matches Patch 4.20. **Minor:** `RecentChampDamage` and `LastVoracityTrigger` static dicts (`KatarinaPackage.cs:32-33`) never prune entries.
- [ ] **Q — Bouncing Blades (`KatarinaQ` / `KatarinaQMis` / `KatarinaQMark`):** 60-160 + 0.45 AP, 4 bounces (-10%/bounce, 400 range) via `Extra[2]` (`KatarinaQMis`), 4s mark dealing 15-75 + 0.15 AP (`KatarinaQ.cs:1-143`, `KatarinaPackage.cs:80-170`); matches `KatarinaQ.ini`. **Bugs:**
  - `ActiveQChains` (`KatarinaPackage.cs:34, 80-89`) is keyed only by `katarina.NetId`; casting Q again (after Voracity reset) while an earlier dagger is still bouncing **overwrites** the active chain.
  - Mark damage inconsistency: AA pop (`KatarinaQMark.OnBeingHit`, `KatarinaQ.cs:135`) uses snapshotted `markDamage`, while spell pop (`KatarinaPackage.ConsumeQMark`, `KatarinaPackage.cs:114`) recomputes from current AP/rank.
  - Missing `BreakSpellShields(target)` and `IsWard` guards in `KatarinaQ`, `KatarinaQMis`, and `TryBounceQ` (`KatarinaPackage.cs:133-147`).
- [ ] **W — Sinister Steel (`KatarinaW` / `KatarinaWHaste`):** 40-180 + 0.25 AP + 0.60 BonusAD, consumes Q mark, +15-35% MS (1s) on champ hit (`KatarinaW.cs:1-80`); matches `KatarinaW.ini`. **Minor:** Missing `BreakSpellShields` and `IsWard` guards.
- [ ] **E — Shunpo (`KatarinaE` / `KatarinaEReduction`):** Blinks 75 behind target, 15% DR (1.5s, skips true dmg — correct for DR), 60-160 + 0.40 AP on enemy + consumes Q mark (`KatarinaE.cs:1-111`); matches `KatarinaE.ini`. **Minor:** Missing `BreakSpellShields` on enemy target; verify `TeleportTo(behind, true)` clamps safely against walls.
- [ ] **R — Death Lotus (`KatarinaR` / `KatarinaRMis` / `KatarinaRGrievousWounds`):** 2.5s channel, 10 ticks (0.25s), 3 closest enemy champs in 550 range via `Extra[0]`, 35-75 + 0.25 AP + 0.375 BonusAD per dagger (total 350-750 + 2.5 AP + 3.75 BonusAD), consumes Q mark, 3s GW (`KatarinaR.cs:1-203`); matches `KatarinaR.ini`. **Bugs:**
  - `nextTick`, `ticksFired`, and `lotusFx` (`KatarinaR.cs:18-20`) are mutable instance fields on `SpellScript` (collision risk in mirror matches if `SpellScript` is shared).
  - `KatarinaRGrievousWounds` has suspicious `BuffName = "Internal_50MS"` (`KatarinaR.cs:183`) and only halves `OnHeal` (doesn't reduce passive HP5 regen unless routed through `OnHeal`).
  - `KatarinaRMis.TargetExecute` omits `BreakSpellShields(target)`.
- **Extras / Cross-Cutting:** `KatarinaRTrigger` / `KatarinaRTriggerSound` are clean empty stubs. Static `ConcurrentDictionary` maps in `KatarinaPackage` never clear.
- **Pending To-Do:**
  - [ ] Key `ActiveQChains` per chain/missile instance instead of `katarina.NetId`, and prune all static maps in `KatarinaPackage` (`KatarinaPackage.cs:32-34, 80-89`).
  - [ ] Move `KatarinaR`'s `nextTick`, `ticksFired`, and `lotusFx` off the `SpellScript` instance fields (`KatarinaR.cs:18-20`), and fix `BuffName = "Internal_50MS"` on `KatarinaRGrievousWounds` (`KatarinaR.cs:183`).
  - [ ] Add `BreakSpellShields` and `IsWard` guards across Q/W/E/R, and unify `KatarinaQMark` damage snapshot vs recompute (`KatarinaQ.cs:135`, `KatarinaPackage.cs:114`).

---

### [ ] Kayle (`Kayle`)

- **Files:** 1 file, ~324 lines (`Characters/Kayle/KayleSpells.cs`)
- **Overview:** Very clean, small Patch 4.20 script (post-4.11 E ratio 0.25 AP) covering Holy Fervor, Reckoning, Divine Blessing, Righteous Fury splash, and Intervention. Notable real bugs: `JudicatorRighteousFuryAttack` lacks dodge/miss, crit, and `ObjBuilding`/`IsWard` guards; `JudicatorHolyFervor.OnHitUnit` lacks `damageSource == ATTACK` and dodge/miss checks; `JudicatorRighteousFury.OnUpdateStats` repeatedly calls `OverrideAutoAttack`; and `JudicatorIntervention.OnDeactivate` unconditionally disables invulnerability.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `22868a07`, `48286279`.
  - Still open: Engine: R on an ally out of range walks there but does not cast (ObjAIBase.cs:1260 checks IsValidTarget, where AlwaysSelf means self only, Spell.cs); The lab cannot tell whether the client lets R target an ally; the server accepts it in range.
  - Play-test: (1) Ult an ally in range, then one out of range; (2) Attack one champion 5 times and look at their armor: it must drop by 15 %, not more; (3) Attack with E on: ranged missile and splash on units nearby.
  - Check in the game client: E ranged attack missile and flaming sword visuals; R on allies (in and out of range).
  - Audit claims below that testing or code reading disproved: E does not lose crits (crit verified); OnHitUnit only fires for basic attacks, no DAMAGE_SOURCE_ATTACK guard needed; R OnDeactivate SetInvulnerable(false) is buff-scoped and does not strip other invulnerability; Missed real bug: E primary damage counted bonus AD twice.
- [x] **Passive — Holy Fervor (`JudicatorHolyFervor` / `JudicatorHolyFervorDebuff`):** -3% Armor & MR per stack (max 5, 5s) on champions (`KayleSpells.cs:268-308`). **Bugs:**
  - `OnHitUnit` (`KayleSpells.cs:281-289`) does not check `damageSource == DamageSource.DAMAGE_SOURCE_ATTACK` or `hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss`.
  - Uses `attacker` instead of `(ObjAIBase)owner` (`KayleSpells.cs:286`).
- [x] **Q — Reckoning (`JudicatorReckoning`):** 60-260 + 0.6 AP + 1.0 BonusAD magic, 35-55% slow (3s), applies 1 Holy Fervor stack on champs (`KayleSpells.cs:11-40, 146-174`); matches `JudicatorReckoning.ini`. **Minor:** Missing `BreakSpellShields` and `IsDead` check.
- [x] **W — Divine Blessing (`JudicatorDivineBlessing`):** 60-240 + 0.45 AP heal, (18-30 + 0.07*AP)% MS (3s) (`KayleSpells.cs:42-67, 176-197`); matches `JudicatorDivineBlessing.ini`. Clean.
- [x] **E — Righteous Fury (`JudicatorRighteousFury` / `JudicatorRighteousFuryAttack` / `JudicatorRighteousFuryAttack2`):** +400 range for 10s, 20-60 + 0.25 AP magic on-hit, +20-40% AD cleave within 300 (`KayleSpells.cs:69-123, 199-231`); matches `JudicatorRighteousFury.ini` (post-4.11 0.25 AP ratio!). **Bugs:**
  - `JudicatorRighteousFuryAttack.TargetExecute` (`KayleSpells.cs:98-119`) has **no `HIT_Dodge`/`HIT_Miss` or `IsDead(target)` guard** — blinded/dodged attacks still deal full AD + magic + splash.
  - Splash loop excludes `BaseTurret` only (`KayleSpells.cs:111`), **not `ObjBuilding` (Inhibitor/Nexus) or wards (`IsWard`)**.
  - Manually calls `ApplyDamage(..., GetTotalAttackDamage(owner), ...)` (`KayleSpells.cs:106`), losing critical strike multiplier.
  - `JudicatorRighteousFury.OnUpdateStats` (`KayleSpells.cs:229`) calls `OverrideAutoAttack` every stat tick instead of once in `OnActivate()`.
- [x] **R — Intervention (`JudicatorIntervention`):** 2/2.5/3s invulnerability, 0 mana, 100/90/80s CD (`KayleSpells.cs:125-141, 233-266`); matches `JudicatorIntervention.ini`. **Bugs:**
  - `OnDeactivate` (`KayleSpells.cs:259`) unconditionally calls `SetInvulnerable(owner, false)`, potentially stripping overlapping invulnerability (e.g. Zhonya's).
  - `OnActivate` (`KayleSpells.cs:247, 252`) passes `target` instead of `owner` as `targetUnit` in `SpellEffectCreate`.
- **Extras / Cross-Cutting:** `JudicatorRighteousFuryAttack2` cleanly inherits `JudicatorRighteousFuryAttack`.
- **Pending To-Do:**
  - [x] Add `damageSource == DAMAGE_SOURCE_ATTACK` and `HIT_Dodge`/`HIT_Miss` guards to `JudicatorHolyFervor.OnHitUnit` (`KayleSpells.cs:281-289`) and use `(ObjAIBase)owner`.
  - [x] Fix `JudicatorRighteousFuryAttack.TargetExecute`: add dodge/miss/dead/`ObjBuilding`/`IsWard` guards and preserve crits (`KayleSpells.cs:98-119`).
  - [x] Move `OverrideAutoAttack` from `OnUpdateStats` to `OnActivate` in `JudicatorRighteousFury` (`KayleSpells.cs:229`).
  - [x] Avoid clobbering unrelated invulnerability in `JudicatorIntervention.OnDeactivate` (`KayleSpells.cs:259`), and pass `owner` instead of `target` in `SpellEffectCreate` (`KayleSpells.cs:247, 252`).

---

### [ ] Kennen (`Kennen`)

- **Files:** 1 file, ~691 lines (`Kennen/KennenSpells.cs`)
- **Overview:** Core Q/W/E/R/Passive mechanics and Patch 4.20 numbers match INI data (`KennenShurikenHurlMissile1`, `KennenBringTheLight`, `KennenLightningRush`, `KennenShurikenStorm`). Main defects are W passive wasted on turrets, E dealing half damage to jungle monsters instead of minions only, missing post-damage death guards before mark/stun/energy, unconditional `SetCanAttack(true)` on E end, and heavy mark-application duplication.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `26430975`.
  - Still open: R: a spell shield blocks only one bolt.
  - Play-test: (1) Three marks stun, a second stun soon after is shorter; (2) E: press again to stop early; he can attack again; (3) R: storm hits people around him while he moves.
  - Check in the game client: mark particles; E form visuals.
  - Audit claims below that testing or code reading disproved: OnHitUnit is attack-only, no guard needed; missing IsDead checks were harmless.
- [x] **Passive — Mark of the Storm (`KennenMarkOfStorm`):** 6.25s mark, 1.0s stun (0.5s diminished within 7s), +25 Energy on 3rd mark match 4.20 (`KennenSpells.cs:23-28,73-91`). Note: Patch 4.20 passive did not deal bonus damage (`Kennen.ini`'s `Passive1Desc` is stale). Bug: mark/stun/energy logic is duplicated 6 times across Q, ExtraSpell1, W, E, R, and `CharScriptKennen` with inconsistent guards. `KennenMarkOfStorm` creates persistent `kennen_mos1/2.troy` particles with `TeamId.TEAM_UNKNOWN` (properly removed on deactivate, `KennenSpells.cs:316-346`).
- [x] **Q — Thundering Shuriken (`KennenShurikenHurlMissile1`):** Damage `75/115/155/195/235 + 0.75 AP`, CD `8/7/6/5/4`, Energy `65/60/55/50/45`, range `1050` match INI. Bugs: `DestroyMissile(missileNetworkID)` called without null check (`KennenSpells.cs:70,134`); no `target.Team == owner.Team` guard in `TargetExecute` (`KennenSpells.cs:53,106`); ExtraSpell1 (`KennenShurikenHurl1.ini`) has stale `Coefficient=0.66`, though script reads `owner.Spells.Q.Data` (`0.75`).
- [x] **W — Electrical Surge (`KennenBringTheLight`):** Active `65/95/125/155/185 + 0.55 AP` and passive `40/50/60/70/80%` total AD every 5th AA match INI. Bugs: `CharScriptKennen.OnHitUnit` (`KennenSpells.cs:632-689`) lacks a `damageSource == DAMAGE_SOURCE_ATTACK` guard; when `KennenDoubleStrikeProc` is ready and Kennen hits a building, line 645 **removes/wastes the proc** without dealing bonus damage; bonus magic damage doesn't call `BreakSpellShields` (`KennenSpells.cs:649`); `CanCast()` (`KennenSpells.cs:148`) doesn't skip buildings (minor); `SelfExecute` (`KennenSpells.cs:174-187`) doesn't check `!unit.Stats.IsDead` after `ApplyDamage` before stunning/granting 25 Energy. ExtraSpell2 (`KennenMegaProc`, `KennenSpells.cs:202-215`) is an unused stub AA (`1,0,0` flags).
- [x] **E — Lightning Rush (`KennenLightningRush`):** `+335` flat MS (matches 4.20 tooltip), ghosted 2s, `10/20/30/40/50` Armor/MR for 4s, `85/125/165/205/245 + 0.6 AP`, +40 Energy on first hit, recastable to cancel. Bugs: line 483 deals `0.5x` damage to **all non-champions including jungle monsters** (`unit is Champion ? damage : damage * 0.5f`), whereas 4.20 tooltip specifies half damage to *minions*; line 434 unconditionally restores `SetCanAttack(owner, true)` on deactivate (can override disarm/stun); line 444 resets `SetPARCostInc(..., 0f)` (clobbers other cost mods); line 446 starts full CD on deactivation (adds up to +2s effective CD); line 490 doesn't check `!unit.Stats.IsDead` after `ApplyDamage` before mark/stun/energy.
- [x] **R — Slicing Maelstrom (`KennenShurikenStorm`):** `80/145/210 + 0.4 AP`, `0.5/0.4/0.33s` interval, `6/10/15` max bolts, max 3 hits per target, `3/4/5s` duration, `550` range match INI. Bugs: line 581 doesn't check `!chosen.Stats.IsDead` after `ApplyDamage` before applying mark/stun/energy; `GetUnitsInArea` doesn't exclude untargetable/stealthed champs.
- **Extras / Cross-Cutting:** No static mutable state leaks. No `TODO`/`FIXME` comments. `KennenKit.IsBuilding` doesn't cover wards (Q/W/E can mark/hit wards if `GetUnitsInArea` includes them).
- **Pending To-Do:**
  - [x] Fix `KennenLightningRush` (`KennenSpells.cs:483`) to deal half damage to minions only, not jungle monsters.
  - [x] Fix `CharScriptKennen.OnHitUnit` (`KennenSpells.cs:632-649`) to check `damageSource == DAMAGE_SOURCE_ATTACK`, avoid consuming `KennenDoubleStrikeProc` on structures, and call `BreakSpellShields`.
  - [x] Extract a shared `KennenKit.ApplyMark` helper and add `!target.Stats.IsDead` checks after `ApplyDamage` in Q/W/E/R (`KennenSpells.cs:65,174,485,579`).
  - [x] Null-check `missileNetworkID` before `DestroyMissile` (`KennenSpells.cs:70,134`) and add `target.Team == owner.Team` guards.
  - [x] Stop `KennenLightningRush.OnDeactivate` (`KennenSpells.cs:434`) from unconditionally overriding `SetCanAttack(true)` when CC'd/dead.
  - [ ] Verify E hit radius (`160f`, `KennenSpells.cs:469`) and E cooldown start timing (cast vs deactivate) in-game.

---

### [ ] Kha'Zix (`Khazix`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `121` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Khazix/Spells/` · 5 `ExtraSpells` · 22 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Evolution system (Q/W/E/R evolve upgrades), Isolation detection, and stealth/leap reset mechanics (`KhazixHunt` quest with Rengar optional).
- [ ] **Passive — Unseen Threat (`KhazixPassive`):** Not implemented. When Kha'Zix is not visible to the enemy team, he gains Unseen Threat, causing his next basic attack against an enemy Champion to deal bonus magic damage and slow.
- [ ] **Q — Taste Their Fear (`KhazixQ`):** Not implemented (CD `3.5`, Cost `25/25/25/25/25`, Range `325`).
- [ ] **W — Void Spike (`KhazixW`):** Not implemented (CD `10`, Cost `55/60/65/70/75`, Range `25000`).
- [ ] **E — Leap (`KhazixE`):** Not implemented (CD `22`, Cost `50/50/50/50/50`, Range `25000`).
- [ ] **R — Void Assault (`KhazixR`):** Not implemented (CD `100`, Cost `100/100/100/0/0`, Range `25000`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `KhazixWMissile`, `KhazixWMissileSides`, `KhazixWMissileSidesEnhanced`, `KhazixPAttack`, `KhazixEInvisMissile`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Khazix/Spells/`.
  - [ ] Implement `CharScriptKhazix` + Passive (`Unseen Threat`).
  - [ ] Implement Q (`KhazixQ`), W (`KhazixW`), E (`KhazixE`), and R (`KhazixR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Khazix"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Kog'Maw (`KogMaw`)

- **Files:** 1 file, ~670 lines (`KogMaw/KogMawSpells.cs`)
- **Overview:** Full Patch 4.20 kit including Q skillshot rework, W range/max-HP proc, E trail, R escalating cost/champ bonus, and passive zombie. Contains one **severe gameplay-breaking bug** in W's AA override (`GetBaseAttackDamage` drops all bonus AD), plus static per-owner dictionaries that leak and collide on rapid casts, and missing `BreakSpellShields` on Q/E/R.
- **Status:** Needs fixes (1 critical bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `6b243606`, `6aac5480`.
  - Still open: A shield blocks E's hit, but standing in the ooze afterwards still slows.
  - Play-test: (1) Die: walk for 4s, then explode, then a normal respawn; (2) W on: longer range and extra damage on attacks; (3) Cast R several times: mana cost goes up each time.
  - Check in the game client: Icathian Surprise zombie movement, visuals and death screen; Void Ooze trail.
  - Audit claims below that testing or code reading disproved: W keeps bonus AD (physical ratio adds it); the real bug was +100% AP on the attack; Q already flies 1000 (missile CastRange), the 975 clamp has no effect; R cost buff does not clobber anything observable.
- [x] **Passive — Icathian Surprise (`KogMawIcathianDisplay` / `KogMawIcathianSurprise`):** 4s untargetable/invulnerable zombie ramping to `+40%` MS and exploding for `100 + 25*lvl` true damage matches 4.20 (`KogMawSpells.cs:310-370`). Bug: `OnDeactivate` (`KogMawSpells.cs:343-370`) explodes and calls `ForceDead(owner)` even if `!expired` (no `if (exploded)` guard).
- [x] **Q — Caustic Spittle (`KogMawQ` / `KogMawQMis`):** Passive `+10/15/20/25/30%` AS (`KogMawSpells.cs:284-289`), active `80/130/180/230/280 + 0.5 AP` + `12/16/20/24/28%` Armor/MR shred for `4s` match INI. Bugs: hardcoded `975f` range (`KogMawSpells.cs:69`) vs `KogMawQMis.ini` `CastRange=1000`; missing `BreakSpellShields(target)` and `target.Team == owner.Team` guard (`KogMawSpells.cs:88-114`); null-unsafe `DestroyMissile` (`KogMawSpells.cs:99`); uses static `KogMawKit.QHit[owner.NetId]` (`KogMawSpells.cs:20,71,95`).
- [x] **W — Bio-Arcane Barrage (`KogMawBioArcaneBarrage` / `KogMawBioArcaneBarrageAttack`):** Range `+130/150/170/190/210`, `2/3/4/5/6% (+1% per 100 AP)` target max HP magic dmg (capped `100` vs neutral monsters), `8s` duration match INI. **CRITICAL BUG:** `KogMawBioArcaneBarrageAttack.TargetExecute` (`KogMawSpells.cs:146-148`) uses `GetBaseAttackDamage(owner)` instead of `GetTotalAttackDamage(owner)` — **every basic attack while W is active ignores ALL bonus AD from items/runes/masteries**.
- [x] **E — Void Ooze (`KogMawVoidOoze` / `KogMawVoidOozeMissile`):** `60/110/160/210/260 + 0.7 AP`, `20/28/36/44/52%` slow, `4s` trail match INI. Bugs: static `KogMawKit.EHit[owner.NetId]` and `ELastNode[owner.NetId]` (`KogMawSpells.cs:21-22,168-169,205-208`) leak and collide on overlapping E casts; hardcoded `1200f` range (`KogMawSpells.cs:165`) vs `KogMawVoidOozeMissile.ini` `CastRange=1500`; trail zone radius `140f` (`KogMawSpells.cs:492`) vs `LineWidth=120`; missing `BreakSpellShields(target)` and `target.Team == owner.Team` guard (`KogMawSpells.cs:200-225`); slow refresh `0.5f` duration on `0.25f` tick.
- [x] **R — Living Artillery (`KogMawLivingArtillery`):** `80/120/160 (+0.5 bonus AD + 0.3 AP)`, `2x` base vs champions, range `1200/1500/1800`, 6s cost stack window (`+40` up to `400` max) match INI. Bugs: missing `BreakSpellShields(unit)` before damage and sight debuff (`KogMawSpells.cs:284-292`); `KogMawLivingArtilleryCost.OnDeactivate` (`KogMawSpells.cs:555`) zeroes `SetPARCostInc(..., 0f)` (clobbers other cost mods); `greenFx`/`redFx` created as persistent and only removed inside the `0.6s` timer (`KogMawSpells.cs:267-273`). Note: `KogMawLivingArtillery.ini` has junk rank 4–5 CD/mana data (safely clamped to 1..3).
- **Extras / Cross-Cutting:** Three static mutable dictionaries (`QHit`, `EHit`, `ELastNode`, `KogMawSpells.cs:20-22`) are never cleaned up on missile end/disconnect/reset. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Fix `KogMawBioArcaneBarrageAttack.TargetExecute` (`KogMawSpells.cs:147`) to use `GetTotalAttackDamage(owner)` instead of `GetBaseAttackDamage(owner)`.
  - [ ] Replace static `QHit`/`EHit`/`ELastNode` (`KogMawSpells.cs:20-22`) with per-missile state or clean up on `OnMissileEnd`/death.
  - [x] Add `BreakSpellShields` and `target.Team == owner.Team` checks to Q (`KogMawSpells.cs:103`), E (`KogMawSpells.cs:221`), and R (`KogMawSpells.cs:284`).
  - [x] Null-check `missileNetworkID` before `DestroyMissile` (`KogMawSpells.cs:99`) and align Q range (`975f` vs `1000`).
  - [x] Guard `KogMawIcathianSurprise.OnDeactivate` (`KogMawSpells.cs:343`) against double execution / non-expiry removal.

---

### [ ] LeBlanc (`Leblanc`)

- **Files:** 1 file, ~741 lines (`Leblanc/LeblancSpells.cs`)
- **Overview:** Full Patch 4.20 kit with Q mark triggers, W/RW dash+return pad swapping, E/RE tether+root, dynamic R Mimic swapping, and Mirror Image clone. Real bugs: **E and RE share the same buff with `REPLACE_EXISTING` (breaking the classic E→RE double chain)**, W/RW use timers with no dash-completion/interruption check, missing `BreakSpellShields` on all damaging spells, dead-target double-hits after `TriggerMarks`, and unconditional `SetCanMove(true)` on root expiry.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `c33177a0`, `7e14ee5f`.
  - Still open: Summoner spells are also blocked during the W dash (0.4 s at most); 60 s passive cooldown icon not checked in the client.
  - Play-test: (1) Press Q in the middle of W: the dash must finish and its damage must land; Q works right after; (2) Let her fall below 40 % health and look from the enemy side: nothing may mark the clone.
  - Check in the game client: E/RE tether beam particles (LeBlanc_Base_E_chain / RE_chain); R button cooldown and mimic icons now that R spells are no longer taken from extra slots; Clone visuals.
  - Audit claims below that testing or code reading disproved: Team and building guards on Q/E/RQ/RE are unnecessary: spell flags already exclude allies and turrets; SetCanMove(true) on root expiry no longer clobbers other CC (engine fixed).
- [x] **Passive — Mirror Image (`LeblancPassive` / `CharScriptLeblanc`):** Drops below `40%` HP → `1s` stealth, `60s` CD, `8s` zero-damage clone with matching HP% (`LeblancSpells.cs:465-486,706-740`). Minor gap: clone has no wander/flee AI script and cannot be Alt-right-click-scripted explicitly beyond default `CloneUnitPet`.
- [x] **Q — Sigil of Malice (`LeblancChaosOrb`):** `55/80/105/130/155 + 0.4 AP` (both impact and mark proc), `3.5s` mark, CD `6s`, mana `50/60/70/80/90`, range `700` match INI. Bugs: missing `BreakSpellShields(target)` (`LeblancSpells.cs:131-140`); `TriggerMarks` runs before `ApplyDamage`/`AddBuff` with no `!target.Stats.IsDead` check afterward; `SelfExecute` (`LeblancSpells.cs:125`) updates `LastMimicSpell` even if Q is cancelled/fizzled.
- [x] **W — Distortion (`LeblancSlide` / `LeblancSlideReturn`):** `85/125/165/205/245 + 0.6 AP`, CD `18/16/14/12/10`, mana `80/85/90/95/100`, range `600`, `4s` return pad match INI. Bugs: `CreateTimer(travel, ...)` (`LeblancSpells.cs:186-206`) deals AoE damage at `land` even if dash was interrupted by CC; missing `BreakSpellShields(unit)` (`LeblancSpells.cs:204`); `LeblancSlideReturn` (`LeblancSpells.cs:213-229`) lacks `CanCast()` root/CC check; `250f` AoE radius vs 4.20 `260`; `WReturnPos` not cleared on return/death.
- [x] **E — Ethereal Chains (`LeblancSoulShackle`):** `40/65/90/115/140 + 0.5 AP` twice, `25%` slow for `1.5s`, then `1.5s` root, CD `14/12.5/11/9.5/8`, mana `80`, range `950` match INI. **CRITICAL BUG:** E and RE both apply `Buffs.LeblancSoulShackle` with `BuffAddType.REPLACE_EXISTING` (`LeblancSpells.cs:263,420`), so landing **RE while E is active overwrites the first chain and cancels its root + 2nd damage proc**. Additional bugs: missing `BreakSpellShields(target)` (`LeblancSpells.cs:253`) and `target.Team == owner.Team` check (`LeblancSpells.cs:251`); no tether beam particle between LeBlanc and target (`LeblancSpells.cs:607-614`); `LeblancSoulShackleNet.OnDeactivate` (`LeblancSpells.cs:676-679`) unconditionally calls `SetCanMove(owner, true)` (overrides overlapping CC).
- [x] **R — Mimic (`LeblancMimic`, `LeblancChaosOrbM`, `LeblancSlideM`, `LeblancSlideReturnM`, `LeblancSoulShackleM`):** RQ/RE `100/200/300 + 0.65 AP` per instance, RW `150/300/450 + 0.975 AP`, CD `40/32/24` match `LeblancMimic.ini`. Bugs: same missing `BreakSpellShields`, dead-target post-`TriggerMarks`, and `Team`/building guards on RQ (`LeblancSpells.cs:301-312`), RW (`LeblancSpells.cs:356-367`), and RE (`LeblancSpells.cs:409-424`); RW has same timer-on-interrupt and missing `CanCast()` on `LeblancSlideReturnM` (`LeblancSpells.cs:381-397`); RE overwrites E buff (above). `LeblancSlideM` cooldown starts on cast and is preserved across `SetMimicSpell` (`LeblancSpells.cs:48-56,574-579`).
- **Extras / Cross-Cutting:** Three static mutable dictionaries (`LastMimicSpell`, `WReturnPos`, `RWReturnPos`, `LeblancSpells.cs:20-22`) are never cleaned up on disconnect/reset. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Give `LeblancSoulShackleM` its own buff class (or `STACKS_AND_OVERLAPS`) so E and RE chains don't overwrite each other (`LeblancSpells.cs:263,420`).
  - [x] Add `BreakSpellShields`, `target.Team == owner.Team` guards, and post-`TriggerMarks` `!target.Stats.IsDead` checks on Q, W, E, RQ, RW, RE.
  - [x] Gate W/RW landing AoE damage on actual dash arrival instead of an unconditional `CreateTimer` (`LeblancSpells.cs:186,348`).
  - [x] Add `CanCast()` CC checks to `LeblancSlideReturn` and `LeblancSlideReturnM` (`LeblancSpells.cs:213,381`).
  - [x] Remove unconditional `SetCanMove(owner, true)` in `LeblancSoulShackleNet.OnDeactivate` (`LeblancSpells.cs:676-679`) and add a tether beam emitter on `LeblancSoulShackle`.

---

### [ ] Lee Sin (`LeeSin`)

- **Files:** 1 file, ~796 lines (`LeeSin/LeeSinSpells.cs`)
- **Overview:** Complete Patch 4.20 kit including Flurry, Q1→Q2, W1→W2 (with ally-champ shield + 50% CD refund, no Iron Will armor per Patch 4.5+), E1→E2 (decaying MS slow, no AS slow per Patch 4.13+), and R knockback+collision knockup. Main defects: Q2 uses a static cast-time position + timer (no homing/interrupt check), W1 lacks an ally/team guard, R lacks a champion-only guard and vertical knockup motion, and CC flags are unconditionally restored on deactivate.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Flurry (`BlindMonkFlurry`):** `+40%` AS for next 2 AAs within `3s`, `+15 Energy` each (`LeeSinSpells.cs:474-490`) matches 4.20. Granted by Q1/Q2/W1/W2/E1/E2/R.
- [ ] **Q — Sonic Wave / Resonating Strike (`BlindMonkQOne` / `BlindMonkQTwo`):** Q1 `50/80/110/140/170 + 0.9 bonus AD`, Q2 `+8% missing HP` (capped `400` vs non-champions), `3s` mark/reveal, CD `11/10/9/8/7`, Energy `50/30` match Patch 4.20 (`BlindMonkQOne.ini` has stale `Coefficient=0.7`). Bugs: `BlindMonkQTwo` (`LeeSinSpells.cs:206-237`) dashes to static `target.Position` and resolves damage via `CreateTimer(travelTime, ...)` (doesn't follow moving/flashing targets, still deals damage if interrupted mid-dash); `execBonus` caps at `400` for all non-champions instead of neutral monsters only (`LeeSinSpells.cs:230`). `BlindMonkQOne.OnActivate` (`LeeSinSpells.cs:506`) uses `ApiFunctionManager.AddUnitPerceptionBubble` properly with `revealStealth: true`.
- [ ] **W — Safeguard / Iron Will (`BlindMonkWOne` / `BlindMonkWTwo`):** Shield `40/80/120/160/200 + 0.8 AP` for `2s` and `50%` CD refund on champion target; Iron Will `5/10/15/20/25%` LS/Spell Vamp for `4s`; CD `14s` match 4.20. Bugs: `TargetExecute` (`LeeSinSpells.cs:271-306`) has **no ally/team guard** (could dash to and shield an enemy if targeted); dashes to static `target.Position`; `BlindMonkWOneShield.OnActivate` (`LeeSinSpells.cs:562`) casts `(ObjAIBase)attacker` with no null check. (Uses `ApiFunctionManager.AddShield`/`RemoveShield`, so it does NOT wipe other shields.)
- [ ] **E — Tempest / Cripple (`BlindMonkEOne` / `BlindMonkETwo`):** E1 `60/95/130/165/200 + 1.0 bonus AD` magic dmg, `350` radius, `4s` reveal; E2 `20/30/40/50/60%` decaying MS slow over `4s`, `575` radius; CD `10s` match 4.20 (`BlindMonkEOne.ini` has stale `Coefficient=0.6`). Bug: `hitAny = true` (`LeeSinSpells.cs:364`) is set even if all enemies hit die from E1 damage, unlocking E2 on nothing. ExtraSpell1 (`BlindMonkETwoMissile`, `LeeSinSpells.cs:419`) is an empty stub.
- [ ] **R — Dragon's Rage (`BlindMonkRKick`):** `200/400/600 + 2.0 bonus AD` physical dmg, `1200` knockback, collision deals same dmg + `1s` knockup, CD `90/75/60` match 4.20 (`BlindMonkRKick.ini` has stale `Coefficient=1`). Bugs: `TargetExecute` (`LeeSinSpells.cs:439-468`) lacks `target is not Champion` / `IsBuilding` guard; unused `dir` variable (`LeeSinSpells.cs:452`); `BlindMonkRKnockup` (`LeeSinSpells.cs:698-714`) has no vertical knockup motion; both `BlindMonkRKickKnockback` (`LeeSinSpells.cs:665-674`) and `BlindMonkRKnockup` (`LeeSinSpells.cs:702-710`) unconditionally set `SetCanMove/Cast/Attack(true)` on deactivate (overrides overlapping CC).
- **Extras / Cross-Cutting:** Static `LeeSinKit.States` (`LeeSinSpells.cs:32`) leaks across games/disconnects and retains `AttackableUnit QMarkedTarget` references. `CharScriptLeeSin` doesn't add `APBonusDamageToTowers`/`ChampionChampionDelta`? (Actually it DOES add both, `LeeSinSpells.cs:721-722`.) No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [ ] Make `BlindMonkQTwo` (`LeeSinSpells.cs:217-237`) and `BlindMonkWOne` (`LeeSinSpells.cs:284`) home on moving targets and cancel damage on dash interrupt.
  - [ ] Add `target.Team != owner.Team` guard in `BlindMonkWOne.TargetExecute` (`LeeSinSpells.cs:271`) and `target is Champion` guard in `BlindMonkRKick.TargetExecute` (`LeeSinSpells.cs:439`).
  - [ ] Restrict Q2's `400` missing-HP cap to neutral monsters (`LeeSinSpells.cs:230`).
  - [ ] Remove unconditional `SetCanMove/Cast/Attack(true)` in `BlindMonkRKickKnockback` / `BlindMonkRKnockup` (`LeeSinSpells.cs:670-674,706-710`) and add knockup vertical motion.
  - [ ] Check `!unit.Stats.IsDead` after E1 damage before setting `hitAny = true` (`LeeSinSpells.cs:364-375`).
  - [ ] Clear `LeeSinKit.States` on disconnect/reset and null-check `attacker` in `BlindMonkWOneShield` (`LeeSinSpells.cs:562`).

---

### [ ] Leona (`Leona`)

- **Files:** 1 file, ~607 lines (`Leona/LeonaSpells.cs`)
- **Overview:** Clean Patch 4.20 implementation of Sunlight, Q stun, W armor/MR + delayed explosion/extension, E line dash/root on last champ, and R center-stun/outer-slow. Main defects: Q deals bonus magic damage to buildings, W snapshots bonus resistances (double-counting its own `LeonaSolarBarrier2` on recast), E lacks root/CC/distance/death safety checks before dashing, and static `ZenithLastChamp` leaks/collides.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `6dbc2dc9`, `1649319d`.
  - Still open: A rooted Leona still dashes when the blade ends; the original script has no check either; Q bonus damage on turrets not confirmed for 4.20.
  - Play-test: (1) Hit a champion with E and press R while flying: she must arrive and the R must land; (2) Use R on Sivir with her shield up: no damage, no stun.
  - Check in the game client: R flare particle timing.
  - Audit claims below that testing or code reading disproved: Q lacks DAMAGE_SOURCE_ATTACK guard: engine only raises OnHitUnit for attacks; Q bonus damage on turrets kept (believed correct; not verified); W double-count not reachable: cooldown outlasts W plus extension; flat resist at no bonus stats measured exactly 60; static ZenithLastChamp is keyed by owner and E cooldown prevents overlap.
- [x] **Passive — Sunlight (`LeonaSunlight`):** `20 + 15 * ((lvl - 1) / 2)` (`20..140`) for `3.5s`, procced only by allied champions, attributes dmg to ally + assist marker to Leona (`LeonaSpells.cs:30-34,277-295`). Matches 4.20.
- [x] **Q — Shield of Daybreak (`LeonaShieldOfDaybreak` / `LeonaShieldOfDaybreakAttack`):** `40/70/100/130/160 + 0.3 AP`, `1.25s` stun, `+50` range, CD `11/10/9/8/7`, mana `45/50/55/60/65` match INI. Bugs: `OnHitUnit` (`LeonaSpells.cs:346-367`) lacks `damageSource == DAMAGE_SOURCE_ATTACK` guard; line 356 applies bonus Q **magic damage to turrets/buildings** before `if (!IsBuilding(target))`; line 360 doesn't check `!target.Stats.IsDead` after `ApplyDamage` before stunning/marking. ExtraSpell1 (`LeonaShieldOfDaybreakAttack`, `LeonaSpells.cs:97-109`) is an unused stub AA.
- [x] **W — Eclipse (`LeonaSolarBarrier` / `LeonaSolarBarrier2`):** `20/30/40/50/60 + 20% bonus Armor/MR` for `3s`, explodes for `60/110/160/210/260 + 0.4 AP`, extends `3s` on hit, CD `14s`, mana `60` match INI. Bugs: lines 134-137 compute bonus resists via `owner.Stats.Armor.Total - baseArmor` instead of `TotalBonus` — if W is recast while `LeonaSolarBarrier2` is active, it **double-counts 20% of its own bonus resists**; hardcoded `450f` explosion radius (`LeonaSpells.cs:408`) vs `LeonaSolarBarrier.ini` `CastRadius=500`; `OnDeactivate` (`LeonaSpells.cs:402`) explodes even if `!expired`; line 416 doesn't check `!unit.Stats.IsDead` after `ApplyDamage` before applying Sunlight.
- [ ] **E — Zenith Blade (`LeonaZenithBlade` / `LeonaZenithBladeMissile`):** `60/100/140/180/220 + 0.4 AP`, `0.5s` root and dash to last enemy champ hit, CD `13/12/11/10/9`, mana `60` match INI. Bugs: missing `target.Team == owner.Team` guard (`LeonaSpells.cs:185`); doesn't check `!target.Stats.IsDead` after `ApplyDamage` before setting `ZenithLastChamp` or Sunlight (Leona can dash to a corpse, `LeonaSpells.cs:195-204`); `LeonaZenithBlade` lacks `CanCast()` root check; `OnMissileEnd` (`LeonaSpells.cs:210-226`) dashes to `lastChamp` with no max-range/untargetable/CC guard (can dash across the map if target Recalled/Teleported); hardcoded `875f` range vs `LeonaZenithBladeMissile.ini` `CastRange=900`.
- [x] **R — Solar Flare (`LeonaSolarFlare`):** `150/250/350 + 0.8 AP`, `0.625s` delay, center (`125`) `1.5s` stun / outer (`250`) `80%` slow for `1.5s`, range `1200`, CD `90/75/60`, mana `100` match INI. Bugs: `Leona_SolarFlare_cas.troy` created with `instant: true` (`LeonaSpells.cs:532`); line 555 doesn't check `!unit.Stats.IsDead` after `ApplyDamage` before applying Sunlight/stun/slow.
- **Extras / Cross-Cutting:** Static `LeonaKit.ZenithLastChamp` (`LeonaSpells.cs:24`) leaks across disconnects/games and collides on rapid E casts. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Move `ApplyDamage` inside `!IsBuilding(target)` (or guard turrets) and check `damageSource == DAMAGE_SOURCE_ATTACK` in `LeonaShieldOfDaybreak.OnHitUnit` (`LeonaSpells.cs:346-360`).
  - [x] Compute W bonus resists from `Armor.TotalBonus`/`MagicResist.TotalBonus` excluding active `LeonaSolarBarrier2`, guard `OnDeactivate` on `expired`, and verify `450f` vs `500` radius (`LeonaSpells.cs:134-137,402,408`).
  - [ ] Add `CanCast()`, team check, post-damage `!IsDead` checks, and max-range/CC check before dashing in `LeonaZenithBlade` (`LeonaSpells.cs:185-226`).
  - [x] Check `!unit.Stats.IsDead` after `ApplyDamage` before applying Sunlight/CC in W and R (`LeonaSpells.cs:416,555`).
  - [x] Replace static `ZenithLastChamp` (`LeonaSpells.cs:24`) with per-cast state.

---

### [ ] Lissandra (`Lissandra`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `127` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Lissandra/Spells/` · 5 `ExtraSpells` · 13 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Iceborn (`LissandraPassive`):** Not implemented. Every 18 seconds Lissandra's next ability costs no Mana. This cooldown is reduced by 1 second whenever Lissandra impairs an enemy's movement with an ability (does not apply to movement-impairing effects from items).
- [ ] **Q — Ice Shard (`LissandraQ`):** Not implemented (CD `6/5.25/4.5/3.75/3`, Cost `85/85/85/85/85`, Range `10000`).
- [ ] **W — Ring of Frost (`LissandraW`):** Not implemented (CD `18`, Cost `50/50/50/50/50`, Range `450`).
- [ ] **E — Glacial Path (`LissandraE`):** Not implemented (CD `0`, Cost `80/85/90/95/100`, Range `25000`).
- [ ] **R — Frozen Tomb (`LissandraR`):** Not implemented (CD `130/105/80`, Cost `100/100/100`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `LissandraWRootMissile`, `LissandraQMissile`, `LissandraEMissile`, `LissandraREnemy`, `LissandraQShards`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Lissandra/Spells/`.
  - [ ] Implement `CharScriptLissandra` + Passive (`Iceborn`).
  - [ ] Implement Q (`LissandraQ`), W (`LissandraW`), E (`LissandraE`), and R (`LissandraR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Lissandra"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Lucian (`Lucian`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `236` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Lucian/Spells/` · 9 `ExtraSpells` · 8 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Lightslinger (`LucianPassive`):** Not implemented. Whenever Lucian uses an ability, his next attack becomes a double-shot.
- [ ] **Q — Piercing Light (`LucianQ`):** Not implemented (CD `9`, Cost `50/55/60/65/70`, Range `500`).
- [ ] **W — Ardent Blaze (`LucianW`):** Not implemented (CD `14`, Cost `60/60/60/60/60`, Range `25000`).
- [ ] **E — Relentless Pursuit (`LucianE`):** Not implemented (CD `18/17/16/15/14`, Cost `40/30/20/10/0`, Range `25000`).
- [ ] **R — The Culling (`LucianR`):** Not implemented (CD `110/100/90`, Cost `100/100/100`, Range `10000`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `LucianPassiveShotDummy`, `LucianRMissile`, `LucianBasicAttack`, `LucianBasicAttack2`, `LucianCritAttack`, `LucianCritAttack2`, `LucianPassiveShot`, `ItemHurricaneAttack`, `LucianWMissile`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Lucian/Spells/`.
  - [ ] Implement `CharScriptLucian` + Passive (`Lightslinger`).
  - [ ] Implement Q (`LucianQ`), W (`LucianW`), E (`LucianE`), and R (`LucianR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Lucian"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Lulu (`Lulu`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `117` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 5 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Pix, Faerie Companion (`LuluPassive`):** Not implemented. Pix is a wild Faerie that accompanies Lulu. Pix will fire a barrage of magical energy at targets that Lulu attacks.
- [ ] **Q — Glitterlance (`LuluQ`):** Not implemented.
- [ ] **W — Whimsy (`LuluW`):** Not implemented.
- [ ] **E — Help, Pix! (`LuluE`):** Not implemented.
- [ ] **R — Wild Growth (`LuluR`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `LuluPassiveMissile`, `LuluQMissile`, `LuluQMissileTwo`, `LuluPassiveMissileController`, `LuluWTwo`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptLulu` + Passive (`Pix, Faerie Companion`).
  - [ ] Implement Q (`LuluQ`), W (`LuluW`), E (`LuluE`), and R (`LuluR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Lulu"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Lux (`Lux`)

- **Files:** 1 file, ~688 lines (`Lux/LuxSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match INI data (`LuxLightBinding`, `LuxPrismaticWave`, `LuxLightStrikeKugel`, `LuxMaliceCannon`). Major defects: **W calls `RemoveShield` which wipes ALL shields on the target**, E spawns instantly without its travel missile or vision reveal, static `BindingContexts`/`ShieldContexts` leak/collide on rapid casts, and R unconditionally re-enables movement on deactivate.
- **Status:** Needs fixes (1 critical bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `102872bc`.
  - Still open: A stun during the 0.5 s R cast does not stop the beam; dying does.
  - Play-test: (1) W: the shield wand flies out and comes back, shielding allies both ways; (2) E: throw it, then press E again to detonate; also let it run out by itself; (3) R: she stands still while casting and the beam hits everyone in the line.
  - Check in the game client: E flight, vision, toggle icon and detonation; W wand out and back; R wind-up.
  - Audit claims below that testing or code reading disproved: P: OnHitUnit only fires for DAMAGE_SOURCE_ATTACK, no guard needed; RemoveShield wipe already fixed in engine.
- [x] **Passive — Illumination (`LuxIlluminatingFraulein` / `CharScriptLux`):** `10 + 8*lvl + 0.2 AP` bonus magic dmg, `6s` duration match 4.20. Bug: `CharScriptLux.OnHitUnit` (`LuxSpells.cs:664`) lacks `damageSource == DAMAGE_SOURCE_ATTACK` guard.
- [x] **Q — Light Binding (`LuxLightBinding` / `LuxLightBindingMis`):** Hits 2 targets; 1st `60/110/160/210/260 + 0.7 AP` + `2s` root, 2nd `50%`, CD `15/14/13/12/11`, mana `50/60/70/80/90` match INI. Bugs: missing `target.Team == owner.Team` guard (`LuxSpells.cs:138`); doesn't check `!target.Stats.IsDead` after `ApplyDamage` before rooting/marking (`LuxSpells.cs:158`); null-unsafe `DestroyMissile` (`LuxSpells.cs:167`); uses static `BindingContexts[owner.NetId]` (`LuxSpells.cs:39,117,143`).
- [x] **W — Prismatic Barrier (`LuxPrismaticWave` / `LuxPrismaticWaveMissile`):** `80/105/130/155/180 + 0.35 AP` shield for `3s` out and back, range `1075`, CD `14/13/12/11/10`, mana `60` match INI. **CRITICAL BUG:** `LuxPrismaticWaveShield.OnDeactivate` (`LuxSpells.cs:397`) calls `RemoveShield(owner, shieldHealth, true, true)` -> `Functions.cs:2027` calls `unit.SetShield(true, true, 0, true)`, **wiping out ALL physical+magical shields on Lux/allies** (Barrier, Locket, Janna E, etc.) whenever W expires/breaks. Also uses static `ShieldContexts[owner.NetId]` (`LuxSpells.cs:40,206,232,251`) and lacks dead-Lux handling if Lux dies before boomerang return (`LuxSpells.cs:261-265`).
- [x] **E — Lucent Singularity (`LuxLightStrikeKugel` / `LuxLightstrikeToggle`):** `60/105/150/195/240 + 0.6 AP`, `20/24/28/32/36%` slow, `5s` duration, CD `10s`, mana `70/85/100/115/130`, range `1100` match INI. Bugs: **spawns zone instantaneously** with no missile flight time (`MissileSpeed=1300` in INI is ignored, `LuxSpells.cs:301`); **missing vision bubble** (4.20 E reveals area inside ring); hardcoded `350f` radius vs `LuxLightStrikeKugel.ini` `CastRadius=275` (`LuxSpells.cs:449,470,495`); `OnDeactivate` resets `SetPARCostInc(..., 0f)` (clobbers other cost mods, `LuxSpells.cs:506`) and doesn't check `!unit.Stats.IsDead` after `ApplyDamage` before applying Illumination (`LuxSpells.cs:502`).
- [x] **R — Final Spark (`LuxMaliceCannon` / `LuxMaliceCannonMis`):** `300/400/500 + 0.75 AP`, `0.5s` delay, `3340` range, `190` width (`halfWidth=95f`), triggers+refreshes Illumination, CD `80/65/50`, mana `100` match INI. Bugs: `LuxMaliceCannonDelay` (`LuxSpells.cs:585,600`) unconditionally calls `SetCanMove(owner, true)` on deactivate (overrides overlapping root/stun); `LuxMaliceCannon_beam.troy` created with `instant: true` (`LuxSpells.cs:592`); doesn't check `!unit.Stats.IsDead` after pre-existing Illumination damage before R damage (`LuxSpells.cs:629-636`).
- **Extras / Cross-Cutting:** Static `BindingContexts`/`ShieldContexts` (`LuxSpells.cs:39-40`) never cleaned up on end/disconnect/reset. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Replace `RemoveShield` in `LuxPrismaticWaveShield.OnDeactivate` (`LuxSpells.cs:397`) with a `Shield` handle (`ApiFunctionManager.AddShield`/`RemoveShield`) or `ReduceShield` so other shields aren't wiped.
  - [ ] Replace static `BindingContexts`/`ShieldContexts` (`LuxSpells.cs:39-40`) with per-cast state.
  - [x] Add missile travel delay and vision bubble to `LuxLightStrikeKugel` (`LuxSpells.cs:301,449-460`) and verify `350f` vs `275` radius.
  - [x] Add `damageSource == DAMAGE_SOURCE_ATTACK` guard in `CharScriptLux.OnHitUnit` (`LuxSpells.cs:664`) and `target.Team` / `!IsDead` / null-missile checks on Q/E/R.
  - [x] Remove unconditional `SetCanMove(owner, true)` in `LuxMaliceCannonDelay.OnDeactivate` (`LuxSpells.cs:600`).

---

### [ ] Malphite (`Malphite`)

- **Files:** 1 file, ~527 lines (`Malphite/MalphiteSpells.cs`)
- **Overview:** Solid Patch 4.20 numbers matching INI data (`SeismicShard`, `Obduracy`, `Landslide`, `UFSlash`), with no static mutable state. Real bugs: **Passive calls `RemoveShield` which wipes ALL shields on Malphite**, W's AA override breaks crits/lifesteal, Q's MS steal drops when the target dies, R's `OnDeactivate` can whiff damage/knockup if `OnMoveEnd` fires without `OnMoveSuccess`, and multiple missing `IsBuilding`/`IsDead`/`BreakSpellShields` guards.
- **Status:** Needs fixes (1 critical bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `a941eab8`.
  - Still open: R lands with a radius of 300 (Riot script) instead of the data value 270; Lee Sin's R still kicks him out of his R (Lee Sin's script, not touched).
  - Play-test: (1) Passive: the shield is back after 10 s without damage and after a respawn; (2) R: dash into a group while someone tries to stun you; it must still land.
  - Check in the game client: R dash animation and knockup arc; W glow and attack animation.
  - Audit claims below that testing or code reading disproved: W AA override does crit (measured raw 558 = 2x); E does not hit turrets; R does not whiff on a clamped dash (ends as success); RemoveShield wipe already fixed.
- [x] **Passive — Granite Shield (`MalphiteShield` / `MalphiteShieldEffect`):** `10%` max HP shield, `10s` out-of-combat recharge match 4.20. **CRITICAL BUG:** `MalphiteShieldEffect.OnDeactivate` (`MalphiteSpells.cs:416`) calls `RemoveShield(owner, shieldHealth, true, true)` -> `Functions.cs:2027` zeroes out ALL physical+magical shields on Malphite (Barrier, Locket, etc.) when Granite Shield breaks.
- [x] **Q — Seismic Shard (`SeismicShard`):** `70/120/170/220/270 + 0.6 AP`, steals `14/17/20/23/26%` MS for `4s`, CD `8s`, mana `70/75/80/85/90`, range `625` match INI. Bugs: missing `BreakSpellShields(target)`, `IsDead`, `IsBuilding`, and `Team` guards (`MalphiteSpells.cs:20-31`); `SeismicShardBuff.OnUpdateStats` (`MalphiteSpells.cs:177-182`) grants Malphite's MS bonus directly from the *target's* debuff — killing the target cancels Malphite's stolen speed early, and lacks null check on `attacker`.
- [x] **W — Brutal Strikes (`Obduracy` / `ObduracyAttack` / `MalphiteCleave`):** Passive cleave `30/38/46/54/62%` AD; active `+20/25/30/35/40%` AD & Armor for `6s`, CD `14s`, mana `25` match INI. Bugs: `ObduracyAttack.TargetExecute` (`MalphiteSpells.cs:59-64`, used via `OverrideAutoAttack`) calls `ApplyDamage(..., 1, 0, 0, false, false, attacker)`, **breaking crits/lifesteal/on-hit procs while W is active**, and lacks `IsDead`; `ObduracyBuff.OnActivate` (`MalphiteSpells.cs:207-208`) snapshots AD/Armor (compounds if recast while active under high CDR); `MalphiteCleave.OnHitUnit` (`MalphiteSpells.cs:256-268`) lacks `HIT_Dodge`/`HIT_Miss`, `IsDead`, and `ObjBuilding` checks, and `DistanceBetweenObjects(owner, unit) >= 200` is too tight (`CastRadius=350`, skips targets behind/beside primary); `CharScriptMalphite.OnUpdateActions` (`MalphiteSpells.cs:495`) needlessly re-adds `MalphiteCleave` every `0.5s` with `25000` duration.
- [x] **E — Ground Slam (`Landslide`):** `60/100/140/180/220 + 0.3 Armor + 0.2 AP`, `-30/35/40/45/50%` AS slow for `3s`, radius `400`, CD `7s`, mana `50/55/60/65/70` match INI (`Landslide.ini` has `Coefficient=0`; script rightly falls back to `0.2f`). Bugs: `GetUnitsInArea` (`MalphiteSpells.cs:91-99`) lacks `IsBuilding` and `IsDead` checks; `SpellEffectCreate` (`MalphiteSpells.cs:90`) passes `target` (possibly null in `SelfExecute`) and `TEAM_NEUTRAL`.
- [x] **R — Unstoppable Force (`UFSlash`):** `200/300/400 + 1.0 AP`, `1.5s` knockup, range `1000`, CD `130/115/100`, mana `100` match INI. Bugs: `OnMoveEnd` (`MalphiteSpells.cs:297-300`) removes the buff without running impact if `OnMoveSuccess` never fired (can whiff entire ult on wall/edge clamp); radius `300` (`MalphiteSpells.cs:309`) vs `UFSlash.ini` `CastRadius=270`; lacks `IsBuilding`/`IsDead` checks (`MalphiteSpells.cs:310-319`); `UnstoppableForceMarker.OnAllowAdd` (`MalphiteSpells.cs:328`) doesn't block `KNOCKUP`/`KNOCKBACK`/`DISARM`/`BLIND`; `UnstoppableForceStun` (`MalphiteSpells.cs:346-358`) nudges targets `+40 X/+40 Z` northeast instead of straight up and unconditionally calls `SetStunned(owner, false)` on deactivate.
- **Extras / Cross-Cutting:** No static mutable state leaks. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Replace `RemoveShield` in `MalphiteShieldEffect.OnDeactivate` (`MalphiteSpells.cs:416`) with `ApiFunctionManager.AddShield`/`RemoveShield` handle so other shields aren't wiped.
  - [x] Move Malphite's Q MS haste to a buff on Malphite so killing the target doesn't cut it short, and add `BreakSpellShields`/guards (`MalphiteSpells.cs:20-31,177-182`).
  - [x] Trigger `UFSlash` landing impact from `OnMoveEnd` as fallback, block knockup/knockback in `UnstoppableForceMarker`, and stop `UnstoppableForceStun` from displacing targets +X/+Z or clearing overlapping stuns (`MalphiteSpells.cs:297-358`).
  - [x] Fix `ObduracyAttack` crit/on-hit flags (`MalphiteSpells.cs:62`) and add `HIT_Dodge`/`HIT_Miss`/`IsBuilding`/`IsDead` guards to `MalphiteCleave` (`MalphiteSpells.cs:256-268`) and `Landslide` (`MalphiteSpells.cs:91-99`).

---

### [ ] Malzahar (`Malzahar`)

- **Files:** 1 file, ~726 lines (`Malzahar/MalzaharSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match INI data (`AlZaharCalloftheVoid`, `AlZaharNullZone`, `AlZaharMaleficVisions`, `AlZaharNetherGrasp`). Contains **3 severe bugs**: W and E mix `GetGameTime()` (seconds) with `ExecutePeriodically` (milliseconds) causing instant double-ticks (extra tick of damage!), and grown Voidling calls `IncPercentPhysicalDamageMod`, which multiplies **bonus AD only** (`Functions.Stats.cs:35-38`, not total AD) plus flat +15 Armor instead of +50%. Missing `BreakSpellShields` on E/R, `IsBuilding` guards on Q/W/E spread, and `APBonusDamageToTowers`/`ChampionChampionDelta` on spawn.
- **Status:** Needs fixes (3 critical bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `3d72f3dc`, `d9639f8f`.
  - Play-test: (1) Kill a minion that has your E on it: the E jumps to the next enemy; (2) Every fourth ability summons a voidling; let it kill a ward; (3) R holds the enemy still until it ends or you move.
  - Check in the game client: Voidling retargeting and growth visuals; R channel ending on cleanse.
  - Audit claims below that testing or code reading disproved: E/W/Q do not hit turrets (spell flags exclude them); Voidling +15 armor already equals +50% of its 30 armor; Q cast range is handled by the engine (walks into range); W cast-time double tick: fixed via seconds helper and tick caps.
- [x] **Passive — Summon Voidling (`AlZaharSummonVoidling` / `AlZaharVoidling`):** 4th spell summons `21s` Voidling (`200 + 50*lvl HP`, `20 + 5*lvl AD`). **CRITICAL BUG:** `AlZaharVoidling.OnUpdateStats` (`MalzaharSpells.cs:326`) calls `IncPercentPhysicalDamageMod(owner, 0.5f)`, which in `Functions.Stats.cs:35-38` calls `AttackDamage.IncPercentBonus(0.5f)` — multiplying **bonus AD only**, not total AD (so a Voidling with 0 bonus AD gets +0 AD). Also line 327 gives flat `+15f` Armor instead of `+50%` Armor (contradicting its own comment). `AlZaharSummonVoidling.Instances` (`MalzaharSpells.cs:279`) is a static dictionary (cleaned on `OnDeactivate`, not on game reset).
- [x] **Q — Call of the Void (`AlZaharCalloftheVoid` / `AlZaharCalloftheVoidMissile`):** `80/135/190/245/300 + 0.8 AP`, `1.4/1.8/2.2/2.6/3.0s` silence, CD `9s`, mana `80/85/90/95/100`, range `900` match INI. Bugs: no cast-range clamp on `castPos` (`MalzaharSpells.cs:36`); `AlZaharCalloftheVoidMissile.TargetExecute` (`MalzaharSpells.cs:86-106`) and the fallback line sweep (`MalzaharSpells.cs:413-431`) lack `IsBuilding` checks (and `TargetExecute` lacks `target.Team == owner.Team`); fallback sweep doesn't check `!IsDead(unit)` after `ApplyDamage` before `ApplySilence`; `TestCubeRender` marker killed via `99999f` true damage (`MalzaharSpells.cs:436`) can trigger death/kill listeners.
- [x] **W — Null Zone (`AlZaharNullZone`):** `4/5/6/7/8% (+1% per 100 AP)` max HP/s, cap `120` vs neutral monsters, `5s` duration, radius `240`, CD `14s`, mana `90/95/100/105/110`, range `800` match INI. **CRITICAL BUG:** `AlZaharNullZoneZone` (`MalzaharSpells.cs:478,533`) initializes `lastTick = GetGameTime() - 1.0f` (**seconds**) then calls `ExecutePeriodically(1.0f, ref lastTick, false)` (**milliseconds**), so tick #2 fires immediately on the very next frame (~0.03s after spawn) — **6 ticks instead of 5 (+20% damage)**. Also: no cast-range clamp (`MalzaharSpells.cs:116`), no `IsBuilding` check (`MalzaharSpells.cs:495`), uses `AlzaharVoidPortal_flat.troy` VFX (`MalzaharSpells.cs:476`), kills marker with `99999f` true damage (`MalzaharSpells.cs:513`).
- [x] **E — Malefic Visions (`AlZaharMaleficVisions`):** `80/140/200/260/320 + 0.8 AP` over `4s`, restores `10/14/18/22/26` mana on spread, CD `15/13/11/9/7`, mana `60/75/90/105/120`, range `650` match INI. **CRITICAL BUG:** `AlZaharMaleficVisions` (`MalzaharSpells.cs:548,605`) initializes `lastTick = GetGameTime()` (**seconds**) then calls `ExecutePeriodically(0.5f, ref lastTick, false)` (**milliseconds**), firing tick #2 immediately on the next frame — **9 ticks instead of 8 (112.5% damage)**. Additional bugs: missing `BreakSpellShields(target)`, `IsBuilding`, `IsDead`, and `Team` checks in `TargetExecute` (`MalzaharSpells.cs:161-171`); `OnDeath` spread (`MalzaharSpells.cs:583-586`) lacks `IsBuilding` check (can jump to turrets/wards); `OnUpdateActions` (`MalzaharSpells.cs:558`) lacks `attacker == null || IsDead(owner)` guard.
- [x] **R — Nether Grasp (`AlZaharNetherGrasp`):** `250/400/550 + 1.3 AP` over `2.5s` (5 ticks), suppression, CD `120/100/80`, mana `100`, range `700` match INI. Bugs: missing `BreakSpellShields(graspedTarget)` (`MalzaharSpells.cs:206`); `ChannelingUpdateActions` (`MalzaharSpells.cs:230-241`) doesn't cancel if target cleanses suppression (QSS/Olaf R) or escapes range; `AlZaharNetherGrasp.OnDeactivate` (`MalzaharSpells.cs:625-630`) unconditionally restores `SetSuppressed(false)` and `SetCanAttack/Move/Cast(true)` (overrides overlapping CC).
- **Extras / Cross-Cutting:** `CharScriptMalzahar.OnActivate` (`MalzaharSpells.cs:697-701`) omits `APBonusDamageToTowers` and `ChampionChampionDelta`. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Fix `lastTick` unit mismatch in `AlZaharNullZoneZone` (`MalzaharSpells.cs:478,533`) and `AlZaharMaleficVisions` (`MalzaharSpells.cs:548,605`) — use `0f` or `GetGameTime() * 1000f` (or stop mixing `ExecutePeriodically` with `GetGameTime()`).
  - [x] Fix `AlZaharVoidling.OnUpdateStats` (`MalzaharSpells.cs:326-327`) so grown Voidling actually gets +50% AD and +50% Armor (use base+bonus scaling instead of bonus-only `IncPercentPhysicalDamageMod`).
  - [x] Add `BreakSpellShields` on E/R (`MalzaharSpells.cs:161,206`), `IsBuilding` guards on Q/W/E spread, and `target.Team` guards on Q/E.
  - [x] Add `APBonusDamageToTowers` and `ChampionChampionDelta` to `CharScriptMalzahar.OnActivate` (`MalzaharSpells.cs:697`).
  - [x] Add suppression-loss/range break check in `AlZaharNetherGrasp.ChannelingUpdateActions` (`MalzaharSpells.cs:230`) and stop unconditional CC resets in `OnDeactivate` (`MalzaharSpells.cs:625-630`).

---

### [ ] Maokai (`Maokai`)

- **Files:** 1 file, ~839 lines (`Maokai/MaokaiSpells.cs`)
- **Overview:** Patch 4.11+ Vengeful Maelstrom rework and all 4.20 numbers match INI data (`MaokaiTrunkLine`, `MaokaiUnstableGrowth`, `MaokaiSapling2`, `MaokaiDrain3`), with no static mutable state. Real bugs: **R toggle-off charges 40 mana again**, **R checks `target is BaseTurret` instead of `attacker` so it reduces turret damage by 20%**, R and Passive sensors use `RENEW_EXISTING` (breaks mirror matches), and missing `IsBuilding` guards on Q/E/R.
- **Status:** Needs fixes (2 critical R bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `351e7718`, `5905c148`.
  - Still open: E: a spell shield blocks the landing but not the later sapling explosion.
  - Play-test: (1) W: roots into the target, also when it walks away; (2) R: switch it on, then off again: damage at the end and the cooldown starts; (3) R: die while it is on; after respawn the button must be the normal R.
  - Check in the game client: W travel visuals; R toggle icon and aura; E toss.
  - Audit claims below that testing or code reading disproved: sensors are not broken in mirrors (stacksExclusive already true); OnHitUnit is attack-only, no guard needed; Q/E/R do not hit turrets.
- [x] **Passive — Sap Magic (`MaokaiSapMagicPass` / `MaokaiSapMagicSensor`):** 5 nearby casts (1400 range) → next AA heals `7%` max HP (`MaokaiSpells.cs:264-334`) matches 4.20. Bugs: `MaokaiSapMagicSensor` uses `BuffAddType.RENEW_EXISTING` (`MaokaiSpells.cs:303`), so in a mirror match only one Maokai receives charges; `OnHitUnit` (`MaokaiSpells.cs:317`) lacks `damageSource == DAMAGE_SOURCE_ATTACK` guard; `readyFx` isn't removed in `OnDeactivate`. ExtraSpell2 (`MaokaiSapMagicMelee`, `MaokaiSpells.cs:222`) is an unused stub AA.
- [x] **Q — Arcane Smash (`MaokaiTrunkLine` / `MaokaiTrunkLineMissile`):** `70/115/160/205/250 + 0.4 AP`, `20/27/34/41/48%` slow for `1.5s`, CD `6s`, mana `45` match INI. Bugs: `ApplyArcaneSmashHit` (`MaokaiSpells.cs:22`) and `MaokaiTrunkLineMissile.TargetExecute` (`MaokaiSpells.cs:108`) lack `IsBuilding` guards (can hit/knockback/slow structures/wards); `dir.Y` not flattened before normalizing fallback `owner.Direction` (`MaokaiSpells.cs:88`).
- [x] **W — Twisted Advance (`MaokaiUnstableGrowth` / `MaokaiUnstableGrowthDash`):** `9/10/11/12/13% (+3% per 100 AP)` target max HP (capped `300` vs non-champions), `1/1.25/1.5/1.75/2.0s` root, CD `13/12/11/10/9`, mana `75`, range `525` match INI. Bugs: `MaokaiUnstableGrowthDash.OnDeactivate` (`MaokaiSpells.cs:422`) unconditionally restores `SetTargetable(true)`, `SetNoRender(false)`, `SetGhosted(false)` (can override overlapping untargetability/stealth); no leash/recall distance check besides `2.0s` timeout.
- [x] **E — Sapling Toss (`MaokaiSapling2` / `MaokaiSaplingFlight` / `MaokaiSaplingAI`):** Landing `40/60/80/100/120 + 0.4 AP`, explosion `80/120/160/200/240 + 0.6 AP`, `50%` slow for `1s`, `35s` duration, CD `12s`, mana `60/70/80/90/100`, range `1100` match INI. Bugs: `MaokaiSaplingFlight` (`MaokaiSpells.cs:486`) and `MaokaiSaplingAI` (`MaokaiSpells.cs:560,597`) lack `IsBuilding` checks (saplings can **chase and explode on turrets/wards**); missing `attacker` null checks; `Vector3.Normalize(targetPos - owner.Position3D)` doesn't zero `Y` (`MaokaiSpells.cs:172`). ExtraSpell3 (`MaokaiSapling2Boom`, `MaokaiSpells.cs:195`) is an empty stub.
- [x] **R — Vengeful Maelstrom (`MaokaiDrain3` / `MaokaiDrain3Toggle`):** Mobile `475`-radius `20%` DR aura up to `10s`, `30` mana/s drain, burst `100/150/200 + 0.5 AP + 2x mitigated` (cap `100/150/200`), CD `40/30/20` match INI. **CRITICAL BUGS:**
  1. `MaokaiDrain3Defense.OnPreDamage` (`MaokaiSpells.cs:807`) checks **`if (target is BaseTurret || target is ObjBuilding)`** (the ally being hit!) instead of checking whether the **damage source/attacker is a turret** — so R **reduces incoming turret damage by 20% and stores it** despite 4.20's non-turret restriction.
  2. `MaokaiDrain3.SelfExecute` (`MaokaiSpells.cs:205-221`) handles toggle-off directly without zeroing `SetPARCostInc` or swapping to `MaokaiDrain3Toggle` — `MaokaiDrain3.ini` has `ManaCost1=40`, so **toggling R OFF charges 40 mana again**.
  3. `MaokaiDrain3Defense` uses `BuffAddType.RENEW_EXISTING` (`MaokaiSpells.cs:717`) (mirror-match conflict) and `MaokaiDrain3.OnDeactivate` (`MaokaiSpells.cs:742`) lacks an `IsBuilding` check on burst.
- **Extras / Cross-Cutting:** No static mutable state leaks. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Fix `MaokaiDrain3Defense.OnPreDamage` (`MaokaiSpells.cs:807`) to exclude incoming **turret** damage (check attacker/source, not `target`).
  - [x] Make toggling off `MaokaiDrain3` free (`SetPARCostInc` or `SetSpell` swap to `MaokaiDrain3Toggle`) (`MaokaiSpells.cs:205-221`).
  - [x] Add `IsBuilding` guards to Q (`MaokaiSpells.cs:22,108`), E (`MaokaiSpells.cs:486,560,597`), and R burst (`MaokaiSpells.cs:742`).
  - [x] Change `MaokaiSapMagicSensor` (`MaokaiSpells.cs:303`) and `MaokaiDrain3Defense` (`MaokaiSpells.cs:717`) to allow multiple Maokais in mirror matches.
  - [x] Add `damageSource == DAMAGE_SOURCE_ATTACK` guard in `MaokaiSapMagicPass.OnHitUnit` (`MaokaiSpells.cs:317`) and remove `readyFx` in `OnDeactivate`.

---

### [ ] Master Yi (`MasterYi`)

- **Files:** 1 file, ~667 lines (`MasterYi/MasterYiSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match INI data (`AlphaStrike`, `Meditate`, `WujuStyle`, `Highlander`). Contains **3 real gameplay bugs**: **E passive +10% AD calls `IncPercentPhysicalDamageMod`, which multiplies bonus AD only (not total AD)**, **E active true damage applies to turrets/buildings**, and **W reduces true damage** (plus leaks `Meditate_eff.troy` particles every tick). Double Strike also omits on-hit effects on the 2nd hit, and static `ScriptedAttack` bool is global.
- **Status:** Needs fixes (3 significant bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `3b3d8970`, `3a73c4f7`.
  - Still open: If the Alpha Strike target dies just as the dash starts, the cast is lost.
  - Play-test: (1) Q hits up to four enemies and Yi reappears next to the target; (2) Every fourth attack strikes twice; (3) E adds true damage to attacks.
  - Check in the game client: Double Strike animation on the fourth attack; Meditate heal particle; Wuju Style on turrets (lab turrets take no attack damage).
  - Audit claims below that testing or code reading disproved: Static ScriptedAttack flag is synchronous, not a mirror-match bug; Teleporting to a dead Alpha Strike primary is normal behaviour; Meditate turretHit cannot interleave.
- [x] **Passive — Double Strike (`MasterYiPassive` / `DoubleStrike`):** Every 4th AA strikes twice (`50%` AD 2nd hit, scales with crit, procs E true dmg, reduces Q CD by `1s`) (`MasterYiSpells.cs:320-353,540-575`). Bugs: 2nd strike does **not** apply on-hit effects (BotRK/Hydra/Feral Flare/etc.); E true damage inside `DoubleStrike.OnActivate` (`MasterYiSpells.cs:333-341`) hits **turrets/buildings**; `CharScriptMasterYi.OnHitUnit` (`MasterYiSpells.cs:604`) reduces Q CD even on `HIT_Dodge`/`HIT_Miss`; uses global `public static bool ScriptedAttack` (`MasterYiSpells.cs:100`).
- [x] **Q — Alpha Strike (`AlphaStrike` / `AlphaStrikeBounce` / `AlphaStrikeTeleport`):** `25/60/95/130/165 + 1.0 Total AD` (`+75/100/125/150/175` minions/monsters), crit `+0.6 Total AD`, up to `4` targets, CD `18/17/16/15/14`, mana `70/80/90/100/110`, range `600` match INI. Bugs: `GetUnitsInArea` (`MasterYiSpells.cs:45`) lacks `IsBuilding` guard; `minionBonus` (`MasterYiSpells.cs:284`) checks `not Champion && not BaseTurret` (applies to wards/inhibitors/nexus); missing `BreakSpellShields(unit)` (`MasterYiSpells.cs:291`); crit bonus (`Effect6Amount=0.6`) ignores Infinity Edge (`MasterYiSpells.cs:287`); teleports to `primary.Position3D` even if `primary` died (`MasterYiSpells.cs:301`); `Vanish(false)` (`MasterYiSpells.cs:314`) unconditionally restores targetability/attack/move/render. ExtraSpell2/3 are stubs (`MasterYiSpells.cs:67-95`).
- [x] **W — Meditate (`Meditate`):** `30/50/70/90/110 + 0.3 AP` per sec for `4s` (`+1%` per `1%` missing HP), `50/55/60/65/70%` DR (halved vs turrets), CD `35s`, mana `50` match INI. Bugs: `Buffs.Meditate.OnPreDamage` (`MasterYiSpells.cs:395`) reduces **TRUE damage** (should skip `DAMAGE_TYPE_TRUE`); `turretHit` boolean set in `OnBeingHit` (`MasterYiSpells.cs:390-394`) can misapply halved DR if hits/DoTs interleave; `Meditate_eff.troy` (`MasterYiSpells.cs:158`) created persistent (`false`) and discarded (`out _`), leaking particles every tick.
- [x] **E — Wuju Style (`WujuStyle` / `WujuStyleVisual` / `WujuStyleSuperChargedVisual`):** Passive `+10%` AD; active `10/15/20/25/30 + 10/12.5/15/17.5/20% Total AD` true dmg for `5s`, CD `18/17/16/15/14`, no cost match INI. **CRITICAL BUGS:**
  1. `WujuStyleVisual.OnUpdateStats` (`MasterYiSpells.cs:409`) calls `IncPercentPhysicalDamageMod(owner, ...)`, which in `Functions.Stats.cs:35-38` calls `AttackDamage.IncPercentBonus(...)` — multiplying **bonus AD only**, not total AD (so with 0 bonus AD items, E passive grants +0 AD).
  2. `WujuStyleSuperChargedVisual.OnHitUnit` (`MasterYiSpells.cs:436`) lacks `IsBuilding` check — **deals bonus true damage to turrets/buildings**.
- [x] **R — Highlander (`Highlander`):** `10s`, `+30/55/80%` AS, `+25/35/45%` MS, slow immunity, `+4s` extend on champ kill/assist, passive `70%` remaining CD refund on basic spells, CD `75s`, mana `100` match INI. Bugs: `OnAllowAdd` (`MasterYiSpells.cs:456`) lacks `attacker != null` check and does **not** block Attack Speed slows (4.20 Highlander grants immunity to both MS and AS slows).
- **Extras / Cross-Cutting:** `public static bool ScriptedAttack` (`MasterYiSpells.cs:100`) is global mutable state (not exception-safe or multi-Yi-safe). No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Fix `WujuStyleVisual.OnUpdateStats` (`MasterYiSpells.cs:409`) so passive +10% AD actually applies (avoid bonus-only `IncPercentPhysicalDamageMod` so base AD is included).
  - [x] Exclude buildings (`IsBuilding`) from Wuju Style true damage in both `WujuStyleSuperChargedVisual.OnHitUnit` (`MasterYiSpells.cs:436`) and `DoubleStrike.OnActivate` (`MasterYiSpells.cs:333`).
  - [x] Skip `DAMAGE_TYPE_TRUE` in `Meditate.OnPreDamage` (`MasterYiSpells.cs:395`), pass `true` (one-shot) or clean up `Meditate_eff.troy` (`MasterYiSpells.cs:158`), and remove the fragile `turretHit` field.
  - [x] Add `BreakSpellShields` and `IsBuilding` guards to `AlphaStrike` (`MasterYiSpells.cs:45,284-291`) and check `HIT_Dodge`/`HIT_Miss` in `CharScriptMasterYi.OnHitUnit` (`MasterYiSpells.cs:604`).
  - [ ] Null-check `attacker` and consider AS-slow immunity in `Highlander.OnAllowAdd` (`MasterYiSpells.cs:456`).
  - [x] Trigger on-hit effects on `DoubleStrike` 2nd hit and replace static `ScriptedAttack` (`MasterYiSpells.cs:100`).

---

### [ ] Miss Fortune (`MissFortune`)

- **Files:** 1 file, ~533 lines (`MissFortune/MissFortuneSpells.cs`)
- **Overview:** One of the cleanest scripts in Batch 4 — no static mutable state, accurate Patch 4.20 numbers across all 4 abilities and Strut (including W's 6% Total AD per stack up to 5+R stacks, E's 3s Patch 4.3+ duration, and R's 8 waves of physical+AP dmg applying Impure Shots). Remaining issues are mostly missing `BreakSpellShields` on Q/Q-bounce, loose Q bounce cone priority, and unstored red-team emitter on E.
- **Status:** Solid baseline
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Strut (`MissFortuneStrut` / `CharScriptMissFortune`):** `+25` flat MS after `5s` without damage, ramping `+8`/s up to `+70` (`MissFortuneSpells.cs:366,473-491`) matches 4.20. Minor note: `OnTakeDamage` breaks Strut on any `damageAmount > 0` (okay for direct/minion hits; only double-check shield absorption interaction in-game).
- [ ] **Q — Double Up (`MissFortuneRicochetShot` / `MissFortuneRShotExtra`):** 1st hit `20/35/50/65/80 + 0.85 Total AD + 0.35 AP`, 2nd hit `40/70/100/130/160 + 1.0 Total AD + 0.5 AP`, CD `7/6/5/4/3`, mana `43/46/49/52/55`, range `550` match INI. Bugs: missing `BreakSpellShields(target)` on both hits (`MissFortuneSpells.cs:86,151`); bounce selection (`MissFortuneSpells.cs:110-128`) uses a wide ~140° rear cone (`dot >= 0.34f`) with flat `-1000f` champion bias (4.20 prioritizes tighter cones and Impure Shots-marked targets first).
- [x] **W — Impure Shots (`MissFortuneViciousStrikes` / `MissFortunePassiveStack` / `MissFortuneGrievousWounds`):** Passive `6%` Total AD magic dmg per stack (max `5`, +`1/2/3` from R ranks), active `+20/30/40/50/60%` AS + Grievous Wounds (`50%` heal cut, `2s`) for `6s`, CD `16s`, mana `30/35/40/45/50` match INI. Clean; skips buildings (`MissFortuneSpells.cs:36,499`).
- [ ] **E — Make It Rain (`MissFortuneScattershot`):** `90/145/200/255/310 + 0.8 AP` over `3s` (12 ticks), `25/35/45/55/65%` slow, radius `350`, range `800`, CD `14/13/12/11/10`, mana `80` match INI and Patch 4.3+ `3s` duration. Minor bugs: `REPLACE_EXISTING` on `owner` (`MissFortuneSpells.cs:217`) cancels an active zone if recast rapidly (e.g., high CDR/URF); `SpellEffectCreate(out zoneFx, out _, ...)` (`MissFortuneSpells.cs:427`) discards the enemy-team emitter handle so only `zoneFx` is removed in `OnDeactivate`; tick boundary `GetTime() - lastTick < 0.25f` (`MissFortuneSpells.cs:436`) could fire a 13th tick at `t == 3.0s`.
- [ ] **R — Bullet Time (`MissFortuneBulletTime`):** `2.0s` channel, 8 waves of `50/75/125 + 0.2 AP` physical dmg + applies Impure Shots stack per wave, `1400` range, `35°` cone (`cosHalfCone=0.953f`), CD `120/110/100`, mana `100` match INI. ExtraSpell2/3/4 are visual/stub missiles (`MissFortuneSpells.cs:295-308`). Minor: no `ChannelingCancelStop`/`ChannelingSuccessStop` (no persistent buff/FX held, so harmless).
- **Extras / Cross-Cutting:** No static mutable state leaks. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [ ] Add `BreakSpellShields(target)` on Q primary and bounce hits (`MissFortuneSpells.cs:86,151`).
  - [ ] Store and remove both team emitters for E's zone particle (`MissFortuneSpells.cs:427`), use `STACKS_AND_OVERLAPS` for rapid casts (`MissFortuneSpells.cs:217`), and cap E ticks at 12.
  - [ ] Refine Q bounce cone priority (tighter cone / Impure Shots priority) (`MissFortuneSpells.cs:110-128`).

---

### [ ] Mordekaiser (`Mordekaiser`)

- **Files:** 1 file, ~590 lines (`Mordekaiser/MordekaiserSpells.cs`)
- **Overview:** Patch 4.20 base numbers match INI data (`MordekaiserMaceOfSpades`, `MordekaiserCreepingDeathCast`, `MordekaiserSyphonOfDestruction`, `MordekaiserChildrenOfTheGrave`), **but has major gaps and bugs**: R is missing the entire **+20% target AP/AD buff, enhanced ghost stats, and R-reactivate ghost control** (while keeping an unported legacy Sunfire/slow/heal ghost aura), `Leech` heals for **pre-mitigation** damage, W can be cast on **enemies**, Q uses a **global static `QSplash`**, and Q/E/R lack `BreakSpellShields`/`IsBuilding`/blind guards.
- **Status:** Has major gaps
- **Progress (2026-12-25): On `main`, awaiting play-test.** Commits: `d7ceb852`, `a89b501b`.
  - Still open: R ghost's 'enhanced stats' not implemented: the 4.20 numbers could not be confirmed; Q damage ratio uses total AD; 4.20 Data Dragon labels it bonus AD (and 1.65 when alone): needs a decision.
  - Check in the game client: R recast and alt+right-click ghost control; R slot icon swaps to the ghost command and back; E hit particle; Removed ghost Sunfire/slow/heal aura.
  - Audit claims below that testing or code reading disproved: The passive's damage source filter already excludes item procs and Ignite.
- [x] **Passive — Iron Man (`MordekaiserIronMan`):** Shield pool `90 + 30*lvl` (`BaseMP=120` in INI + `30` per `OnLevelUp`), `35%` champs / `17.5%` non-champs, `3%/s` decay match 4.20 (`MordekaiserSpells.cs:490-544`). Bugs: `OnLevelUp` (`MordekaiserSpells.cs:506`) drifts if Morde spawns above lvl 1 or skips levels; `OnDealDamage` (`MordekaiserSpells.cs:518-524`) doesn't exclude `IsBuilding`/item/summoner sources (grants 17.5% on Ignite/DFG/Liandry's); no `OnPreDamagePriority` set.
- [x] **Q — Mace of Spades (`MordekaiserMaceOfSpades` / `MordekaiserNukeOfTheBeast`):** Cost `25/32/39/46/53` HP, `80/110/140/170/200 + 1.0 Total AD + 0.4 AP` (`×1.65` isolated = `132..330 + 1.65 AD + 0.66 AP`), bounces to 3 targets in `450`, CD `8/7/6/5/4` match INI. Bugs: **global `public static float QSplash`** (`MordekaiserSpells.cs:17,264,74`) races across mirror matches / concurrent Qs; `OnHitUnit` (`MordekaiserSpells.cs:244`) lacks `HIT_Dodge`/`HIT_Miss` check (consumes Q while blinded); `nearby` (`MordekaiserSpells.cs:253`) only skips `BaseTurret` (not `ObjBuilding`/wards); `MordekaiserNukeOfTheBeast.TargetExecute` (`MordekaiserSpells.cs:69`) lacks `BreakSpellShields`.
- [x] **W — Creeping Death (`MordekaiserCreepingDeathCast` / `MordekaiserCreepingDeath`):** Cost `26/32/38/44/50` HP, `+10/15/20/25/30` Armor/MR, `24/38/52/66/80 + 0.2 AP` DPS for `6s`, CD `20/18/16/14/12` match INI (`MordekaiserCreepingDeath.ini` has stale `E1=[8/16/24/32/40]`; script rightly uses `W.Data`). **CRITICAL BUG:** `TargetExecute` (`MordekaiserSpells.cs:89-99`) has **NO ally/team check and NO `IsBuilding` check** — Mordekaiser can cast Creeping Death **on enemies** (buffing their Armor/MR!) or structures. Also ticks use `350f` radius vs `CastRadius=300` and only skip `BaseTurret` (`MordekaiserSpells.cs:325`).
- [x] **E — Siphon of Destruction (`MordekaiserSyphonOfDestruction`):** Cost `24/36/48/60/72` HP, `70/115/160/205/250 + 0.6 AP`, range `650`, half-angle `25°` (`50°` cone), CD `6s` match INI. Bugs: missing `IsBuilding` check (`MordekaiserSpells.cs:146`), missing `BreakSpellShields(unit)` (`MordekaiserSpells.cs:158`), no hit VFX on struck targets (`MordekaiserSpells.cs:161`).
- [x] **R — Children of the Grave (`MordekaiserChildrenOfTheGrave` / `MordekaiserCOTGDot` / `MordekaiserCOTGRevive` / `MordekaiserCOTGPet`):** `24/29/34% (+4% per 100 AP)` target max HP (half upfront + half over 10 ticks), `30s` ghost, CD `120/105/90` match INI. **CRITICAL GAPS & BUGS:**
  - `MordekaiserChildrenOfTheGrave` and `MordekaiserCOTGSelf` buffs (`MordekaiserSpells.cs:353-366`) are **empty stubs** — Mordekaiser never receives **20% of the target's AP and AD**.
  - Ghost receives **no enhanced stats** (only `SetFullHealth`, `MordekaiserSpells.cs:424`), and `CloneUnitPet` result isn't null-checked (`MordekaiserSpells.cs:423-425`).
  - **Cannot reactivate R to control the ghost** (no recast swap/order handler).
  - `MordeKit.Leech` (`MordekaiserSpells.cs:28-34`) heals for **100% of pre-mitigation damage** instead of post-mitigation damage dealt.
  - `MordekaiserCOTGPet` (`MordekaiserSpells.cs:449-467`) runs an **unported legacy Sunfire aura** (`Effect2Amount = 65/75/85` DPS + `20%` slow + pre-mitigation heal) that was not part of Patch 4.20.
  - Missing `BreakSpellShields(target)` and `IsDead(target)` guard (`MordekaiserSpells.cs:177-194`).
- **Extras / Cross-Cutting:** Global `public static float QSplash` (`MordekaiserSpells.cs:17`). Note: `Mordekaiser.ini` has stale Annie lore and Shaco spell descriptions (cosmetic only). `CloneUnitPet` correctly assigns ghost ownership to Mordekaiser via `_petOwner` (`CInstance.cs:37`).
- **Pending To-Do:**
  - [ ] Implement R's **+20% target AP/AD buff** on Mordekaiser, **enhanced ghost stats**, null-check `ghost`, and **R reactivation ghost control** (`MordekaiserSpells.cs:353-425`).
  - [x] Remove the bogus Sunfire/slow/heal aura from `MordekaiserCOTGPet` (`MordekaiserSpells.cs:449-467`) and fix `MordeKit.Leech` (`MordekaiserSpells.cs:28-34`) to heal from post-mitigation damage.
  - [x] Add ally-team and non-building guards to `MordekaiserCreepingDeathCast.TargetExecute` (`MordekaiserSpells.cs:89-99`).
  - [x] Replace global `MordeKit.QSplash` (`MordekaiserSpells.cs:17`) with per-cast/per-owner state, add `HIT_Dodge`/`HIT_Miss` guard to Q (`MordekaiserSpells.cs:244`), and add `BreakSpellShields`/`IsBuilding` guards to Q/W/E/R.
  - [x] Exclude non-ability/structure sources from `MordekaiserIronMan.OnDealDamage` (`MordekaiserSpells.cs:518-524`).

---

### [ ] Morgana (`Morgana`)

- **Files:** 1 file, 426 lines (`Morgana/MorganaSpells.cs`)
- **Overview:** Core 4.20 kit numbers match `DarkBindingMissile.ini`, `TormentedSoil.ini`, `BlackShield.ini`, and `SoulShackles.ini`, and all `.troy` files exist. However, R tether break range is drastically too short (625 vs 1050), W ticks at 1s instead of 0.5s, and E Black Shield has CC-blocking gaps and wipes all magic shields on deactivate.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `fc2149e6`, `17297908`.
  - Still open: Open question for the user: R tether range stays at 625.
  - Play-test: (1) R: enemies who stay close are stunned at the end, those who run away are not; (2) E on an ally stops stuns and magic damage; (3) W hurts more on wounded enemies.
  - Check in the game client: Tormented Soil pool after Morgana dies; Soul Shackles beam.
  - Audit claims below that testing or code reading disproved: R break range 1050: the League wiki lists tether radius 625 and no patch changing it, so 625 was kept; Black Shield must not require shieldHealth > 0: the spell that breaks the shield should still have its CC blocked; RemoveShield wipe already fixed in the engine.
- [x] **Passive — Soul Siphon (`EmpathizeAura`):** Correct 10/15/20% spell vamp at levels 1/7/13 (`MorganaSpells.cs:369-405`).
- [x] **Q — Dark Binding (`DarkBindingMissile`):** Matches 4.20 damage (`80-300 + 0.9 AP`), root (`2-3s`), CD (`11s`), mana (`50-90`), and range (`1300`). ExtraSpell1 alias `DarkBinding` inherits it. `Buffs.DarkBindingMissile` uses global `SetCanMove(owner, false/true)` (`MorganaSpells.cs:143-154`), risking early unlock of overlapping roots/stuns.
- [x] **W — Tormented Soil (`TormentedSoil`):** Matches missing-HP scaling lerp (`Effect5`→`Effect6`, `0.22`→`0.33 AP`), 5s duration, 280 radius. **Bugs:** ticks every `1f` (5 ticks, `MorganaSpells.cs:185,207`) instead of 4.20's `0.5s` (10 ticks); `AddBuff(..., REPLACE_EXISTING)` (`MorganaSpells.cs:55`) means a second W overwrites the first puddle; `this.rank` field (`MorganaSpells.cs:174`) is stored and unused.
- [x] **E — Black Shield (`BlackShield`):** Absorbs magic damage (`70-350 + 0.7 AP`, 5s) properly via `OnPreDamage`. **Bugs:** `OnAllowAdd` (`MorganaSpells.cs:243`) omits `BuffType.FLEE` and `BuffType.POLYMORPH` (real 4.20 disables) and doesn't check `shieldHealth > 0`, so CC can still be blocked for up to one tick after shield reaches 0; `OnDeactivate` calls `RemoveShield(owner, shieldHealth, true, false)` (`MorganaSpells.cs:268`), which calls `unit.SetShield(false, true, 0, true)` (`Functions.cs:2027`) and zeroes the entire magic-shield pool even from other sources.
- [x] **R — Soul Shackles (`SoulShackles`):** `CanCast()` checks enemy champs in 625f (matches 4.20). **Bugs:** `OnUpdateActions` breaks the tether at `DistanceBetweenObjects(owner, attacker) > 625f` (`MorganaSpells.cs:358`) instead of Patch 4.20's **1050** break range (latch is 625, break is 1050); `OnDeactivate` (`MorganaSpells.cs:334`) triggers second damage+stun on `!broken && GetGameTime() - started >= 2.9f` instead of checking `expired`, so cleansing at ≥2.9s still detonates the stun/damage; missing true sight/vision on tethered targets.
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Morgana` still exists (overridden). No static mutable state leaks.
- **Pending To-Do:**
  - [ ] Fix Soul Shackles tether break distance from `625f` to `1050f` (`MorganaSpells.cs:358`).
  - [ ] Check `expired` instead of `GetGameTime() - started >= 2.9f` in `SoulShackles.OnDeactivate` (`MorganaSpells.cs:334`), and grant vision of tethered targets.
  - [x] Add `BuffType.FLEE` and `BuffType.POLYMORPH` plus `shieldHealth > 0` guard in `BlackShield.OnAllowAdd` (`MorganaSpells.cs:243`).
  - [x] Change `BlackShield.OnDeactivate` (`MorganaSpells.cs:268`) to avoid wiping unrelated magic shields (use `ReduceShield` or `Shield` object API).
  - [x] Update `TormentedSoil` to tick every `0.5s` (10 ticks at half damage) and use `STACKS_AND_OVERLAPS` (`MorganaSpells.cs:55,185,207`); remove unused `rank` field (`MorganaSpells.cs:174`).

---

### [ ] Nami (`Nami`)

- **Files:** 1 file, 576 lines (`Nami/NamiSpells.cs`)
- **Overview:** Complete kit structure with matching ExtraSpell slot indices (`ExtraSpell1=NamiRMissile`, `ExtraSpell4/5=NamiWMissileEnemy/Ally`, `ExtraSpell6=NamiQMissile`) and accurate 4.20 numbers. Real bugs include W bounce range cut nearly in half by `.ini` `BounceRadius=375`, shared static W bounce hit-list across casts, Q using a fast targeted `TestCube` dummy minion with no cleanup/timeout, almost no Q/W/R VFX, and missing building/self-haste guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `4d6cf2ec`, `ac6710f4`.
  - Play-test: (1) Q an enemy: bubble and stun; (2) W with an ally and enemies near: each is hit or healed once; (3) E on an ally who then attacks.
  - Check in the game client: Q indicator/pop/debuff, W hit, R hit and passive particles; W bounce range 725 feel (unverified against a 4.20 source; data says 375/450).
  - Audit claims below that testing or code reading disproved: NamiQ already had the 0.7s fixed travel time (MissileFixedTravelTime); global CC flag reset no longer applies (buff-scoped flags).
- [x] **Passive — Surging Tides (`Nami_passive` / `SurgingTides`):** Grants `+40 (+0.1 AP)` MS decaying in 4 steps over 1.5s using `lifeTime` (`TimeElapsed`, `NamiSpells.cs:357`). **Gap:** `NamiR` skips `target == owner` (`NamiSpells.cs:305`), so Nami doesn't receive Surging Tides when her own wave starts at her position.
- [x] **Q — Aqua Prison (`NamiQ`, `NamiQMissile`):** Numbers match (`75-295 + 0.5 AP`, `1.5s` stun, `14-10s` CD). **Bugs:** spawns an invulnerable `"TestCube"` minion at `pos` (`NamiSpells.cs:120`) and fires targeted `NamiQMissile` (`MissileSpeed=2500` in `.ini`) instead of fixed ~0.875s travel time (point-blank pops instantly; if missile is blocked or Nami dies, `TestCube` can orphan forever with no timeout); `NamiQMissile` AoE has no `IsBuilding` guard; doubles up `ApplyStun` + `Buffs.NamiQDebuff` (`NamiSpells.cs:157-158`), where `NamiQDebuff` resets global `SetCanAttack/Move/Cast(true)` on expiry. Zero bubble VFX.
- [x] **W — Ebb and Flow (`NamiW`, `NamiWMissileAlly`, `NamiWMissileEnemy`):** Damage (`70-230 + 0.5 AP`), heal (`65-185 + 0.3 AP`), and bounce scaling (`0.85 + 0.075 * AP/100`) match 4.20. **Bugs:** `NamiKit.Hits` (`NamiSpells.cs:20`) is a `static Dictionary<uint, List<uint>>` keyed only by Nami's `NetId`, so overlapping W casts wipe the prior cast's hit list (causing double-hits/extra bounces) and never clean up; `float radius = data.BounceRadius > 0 ? data.BounceRadius : 725f;` (`NamiSpells.cs:76`) reads `NamiW.ini`'s **`BounceRadius=375`**, halving the real 4.20 bounce range of **725**.
- [x] **E — Tidecaller's Blessing (`NamiE`, `NamiEbuff`):** Numbers match (`25-85 + 0.2 AP`, `15-35% + 5%/100 AP` slow for 1s, 3 charges, 6s). **Bug:** `NamiEbuff.OnHitUnit` (`NamiSpells.cs:426`) skips `BaseTurret` but not `ObjBuilding`, wards, or dead targets.
- [x] **R — Tidal Wave (`NamiR`, `NamiRMissile`):** Damage (`150-350 + 0.6 AP`), knockup (`0.5s`), slow (`50-70%`, `2s..4s` ramp over `2750`), and `NamiRMissile.ini` flags (`117760`, includes friends+enemies) match 4.20. **Bugs:** misses `IsBuilding` guard; skips `target == owner` (`NamiSpells.cs:305`) for passive haste; `NamiRKnockup` and `NamiRVision` (`NamiSpells.cs:551-561`) write global non-ref-counted status flags.
- **Extras / Cross-Cutting:** Only 3 particles referenced across the entire file (`Nami_E_buf.troy`, `Nami_E_tar.troy`, `Global_Slow.troy`); no Q/W/R/Passive VFX in script. `CharScriptNami` omits `OnDisconnect`. Unused stub classes `NamiQDummyMissile`, `NamiWAlly`, `NamiWEnemy`.
- **Pending To-Do:**
  - [x] Use 725f bounce range on Nami W (fix `NamiW.ini` `BounceRadius=375` or stop reading it at `NamiSpells.cs:76`).
  - [x] Replace `NamiKit.Hits` static per-caster dictionary (`NamiSpells.cs:20`) with per-cast state/list.
  - [x] Give `NamiQ` a fixed travel time (~0.875s), cleanup timer for orphaned `TestCube` (`NamiSpells.cs:120`), `IsBuilding` guard, and remove duplicate stun/global flag reset (`NamiSpells.cs:157-158`).
  - [x] Guard `NamiEbuff.OnHitUnit` (`NamiSpells.cs:426`) against `ObjBuilding`/wards/dead targets and `NamiRMissile` against buildings.
  - [x] Apply Surging Tides to Nami herself on R cast/hit (`NamiSpells.cs:305`).
  - [ ] Add missing Q/W/R/Passive `.troy` VFX and verify in client.

---

### [ ] Nasus (`Nasus`)

- **Files:** 1 file, 552 lines (`Nasus/NasusSpells.cs`)
- **Overview:** Faithful 4.20 kit numbers matching all four `.ini` files and valid particles. Concrete bugs: Q grants stacks using pre-mitigation damage (awards free stacks on non-lethal hits), Q lacks its +25 attack range, W uses additive instead of multiplicative slow, and R converts pre-mitigation aura damage into bonus AD.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `d402ea80`, `ae63fad8`.
  - Still open: R aura does not break spell shields; A crit also multiplies the Q stack bonus: not confirmed for 4.20.
  - Play-test: (1) Last-hit with Q and watch the stacks grow; (2) Put E under a group of minions; (3) R in a fight: he grows and drains nearby enemies.
  - Please confirm: bot auto-Q last hit helper.
  - Check in the game client: Q range and stack counter tooltip.
- [x] **Passive — Soul Eater (`NasusPassive`):** Correct `10/15/20%` life steal at lvls `1/7/13`. **Bugs:** `QStacks` is a static `Dictionary<uint, int>` (`NasusSpells.cs:176`, reset on `OnActivate`, never removed on disconnect); bot last-hit helper inside `OnHitUnit` (`NasusSpells.cs:206-223`) doesn't check `GetCanCast(nasus)`/silenced and bypasses `OnSpellCast` (no Spellblade/Sheen proc).
- [x] **Q — Siphoning Strike (`NasusQ`):** Damage (`30-110 + stacks`), CD (`8-4s`, deferred until hit/expiry) match `NasusQ.ini`. **Bugs:** missing **+25 bonus attack range** while `NasusQ` buff is active; `bool willKill = preHp > 0 && damageAmount >= preHp;` (`NasusSpells.cs:303`) checks **pre-mitigation** damage, ignoring armor/shields/reductions and awarding phantom stacks on non-kills; `IsLargeUnit` (`NasusSpells.cs:317`) checks `HealthPoints.Total >= 750f`, so late-game regular melee minions can grant double stacks (+6); does not grant stacks on ward kills (4.20 gave +3).
- [x] **W — Wither (`NasusW`):** Slow ramp (`35%` → `47/59/71/83/95%` over `5s`) and half AS slow match 4.20. **Bug:** uses additive `IncPercentMovementSpeedMod(owner, -slow)` (`NasusSpells.cs:372`) instead of `IncPercentMultiplicativeMovementSpeedMod`.
- [x] **E — Spirit Fire (`NasusE`, `NasusEZone`, `NasusEArmorShred`):** Initial burst (`55-215 + 0.6 AP`), DoT (`11-43 + 0.12 AP`/s), shred (`20-40`), 380 radius, 650 range match `NasusE.ini`. Uses `STACKS_AND_OVERLAPS` properly. Minor: `nextTick = GetGameTime() + 1f` (`NasusSpells.cs:402,428`) on a 5.0s buff can miss the 5th DoT tick at expiry.
- [x] **R — Fury of the Sands (`NasusR`):** `+300/450/600` HP, `+50` range, `3/4/5% (+1%/100 AP)` max HP/s magic aura (cap 240/s), 15s, 6.375% conversion capped at 300 AD match 4.20. **Bug:** `bonusAd` accumulates **pre-mitigation** `dmg` (`NasusSpells.cs:528`) instead of actual post-mitigation damage dealt (counts overkill/shielded/mitigated damage).
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Nasus` still exists (overridden). All `.troy` assets exist in `ContentCache`.
- **Pending To-Do:**
  - [x] Award Nasus Q stacks on actual lethal kill (`OnKill` or post-mitigation death check) instead of pre-mitigation `damageAmount >= preHp` (`NasusSpells.cs:303`), and replace the `>= 750f` HP heuristic in `IsLargeUnit` (`NasusSpells.cs:317`).
  - [x] Add `+25` attack range to `Buffs.NasusQ.OnUpdateStats` (`NasusSpells.cs:235`).
  - [x] Switch `NasusW.OnUpdateStats` from `IncPercentMovementSpeedMod` to `IncPercentMultiplicativeMovementSpeedMod` (`NasusSpells.cs:372`).
  - [x] Accumulate `NasusR` `bonusAd` from actual post-mitigation damage dealt (`NasusSpells.cs:528`).
  - [x] Ensure `NasusEZone` delivers all 5 DoT ticks (`NasusSpells.cs:402,428`) and check `GetCanCast` in bot auto-Q helper (`NasusSpells.cs:206`).

---

### [ ] Nautilus (`Nautilus`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `111` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 6 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Staggering Blow (`NautilusPassive`):** Not implemented. Nautilus' basic attacks deal bonus physical damage and immobilize his targets. This effect cannot happen more than once every few seconds on the same target.
- [ ] **Q — Dredge Line (`NautilusAnchorDrag`):** Not implemented.
- [ ] **W — Titan's Wrath (`NautilusPiercingGaze`):** Not implemented.
- [ ] **E — Riptide (`NautilusSplashZone`):** Not implemented.
- [ ] **R — Depth Charge (`NautilusGrandLine`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `NautilusAnchorDragMissile`, `NautilusRavageStrikeAttack`, `NautilusSplashZoneSplash`, `NautilusGrandLine`, `NautilusBackswingAttack`, `NautilusWideswingAttack`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptNautilus` + Passive (`Staggering Blow`).
  - [ ] Implement Q (`NautilusAnchorDrag`), W (`NautilusPiercingGaze`), E (`NautilusSplashZone`), and R (`NautilusGrandLine`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Nautilus"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Nidalee (`Nidalee`)

- **Files:** 1 file, 821 lines (`Nidalee/NidaleeSpells.cs`)
- **Overview:** Reworked 4.10+/4.20 kit is thoroughly implemented with level-1 R, form cooldown save/restore, Hunt reset on human→cougar, and valid `Nidalee_Spear` / `Nidalee_Cougar` models and `.troy` particles. Real bugs: Prowl/Hunting grants +30% MS toward fog-of-war/stealthed enemies (free radar), single-slot static `JavelinOrigin` corrupts overlapping Q throws, `ReducePounceCooldown` ignores CDR, Bushwhack ground particle is never removed, and Takedown lacks +75 range and dodge/miss guards.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Prowl / Hunt (`NidaleePassiveHunt`, `Prowl`, `NidaleePassiveHunted`, `NidaleePassiveHunting`):** **Bug:** `Prowl` (`NidaleeSpells.cs:450`) and `NidaleePassiveHunting` (`NidaleeSpells.cs:512`) grant `+30% MS` whenever facing an enemy champion within 5500 units **without checking `CanSeeTarget` / visibility / stealth** — acts as a fog-of-war radar. Also missing ghosting while moving toward Hunted targets. `TriggerHunt` correctly restricts to champions for 4.20 and resets human R CD.
- [ ] **Human Q — Javelin Toss (`JavelinToss`):** Scaling `50-150 (+0.4 AP)` at `≤525` to `3x` at `≥1300` matches `JavelinToss.ini`. **Bug:** `NidaleeKit.JavelinOrigin` (`NidaleeSpells.cs:18,113,125`) is a single `Vector3` per Nidalee `NetId`, so a second Q cast before impact overwrites the first cast's origin.
- [ ] **Human W — Bushwhack (`Bushwhack`, `BushwhackDamage`):** Properly hardcodes 4.20 rework DoT (`20-100 + 10-18% [+2%/100 AP]` current HP over 4s, `NidaleeSpells.cs:632-634`) because `Bushwhack.ini` still carries stale pre-rework `Effect1=40..60`. **Bug:** `NidaleeKit.FxPos(attacker, "Nidalee_Base_W_TC_Green.troy", owner.Position3D)` (`NidaleeSpells.cs:550`) is never stored or removed when the trap springs or expires. `Bushwhack` uses global `SetCanMove(owner, false)` (`NidaleeSpells.cs:548`). Duplicate perception bubbles on both `NidaleePassiveHunted` and `BushwhackDamage`.
- [ ] **Human E — Primal Surge (`PrimalSurge`):** Heal `45-205 + 0.5 AP`, AS `20-60%` for 7s matches `PrimalSurge.ini` (`Flags=67584`, `AffectFriends|AffectHeroes`). Minor: omits `ApplyAssistMarker` on ally heal.
- [x] **R — Aspect of the Cougar (`AspectOfTheCougar`):** Starts at level 1 (`NidaleeSpells.cs:800`), swaps spells and character data (`Nidalee_Cougar`), saves/restores cooldowns via static dicts (`HumanCdEnd`, `CougarCdEnd`, `NidaleeSpells.cs:19-20`).
- [ ] **Cougar Q — Takedown (`Takedown`, `Nidalee_CougarTakedownAttack`):** Correct 4.20 scaling (`4/20/50/90 + 0.75 total AD + 0.36 AP`, `1x..2.5x` missing HP, `+33%` vs Hunted). **Bugs:** missing **+75 bonus attack range**; no `HitResult.HIT_Dodge`/`HIT_Miss` guard (`NidaleeSpells.cs:291` area); buff expiry without attacking never starts the 5s cooldown.
- [ ] **Cougar W — Pounce (`Pounce`):** Range 375 (750 on Hunted), `50/100/150/200 + 0.3 AP` matches `AspectOfTheCougar.ini`. **Bugs:** `Move(owner, dest, ..., 16f, 0)` (`NidaleeSpells.cs:350`) has no `GetCanMove(owner)` check and no explicit wall-hop flag; `ReducePounceCooldown(owner, 1.5f)` (`NidaleeSpells.cs:52,780,817`) ignores CDR; `OnDeactivate` calls `Land()` unconditionally even if interrupted mid-leap. Note: line 776 consumes `NidaleePassiveHunted` on enhanced Pounce (verify against 4.20 — Takedown is the primary Hunt consumer).
- [ ] **Cougar E — Swipe (`Swipe`):** `70/130/190/250 + 0.45 AP` in 350f 180° cone matches `.ini`. **Bug:** `ReducePounceCooldown(owner, 1.5f)` (`NidaleeSpells.cs:403`) ignores CDR.
- **Extras / Cross-Cutting:** Three static `Dictionary<uint, ...>` stores (`JavelinOrigin`, `HumanCdEnd`, `CougarCdEnd`, `NidaleeSpells.cs:18-20`) are never cleaned up on disconnect/game end. `CBProject-Converted/Characters/Nidalee` still exists (overridden).
- **Pending To-Do:**
  - [ ] Add `CanSeeTarget` / visibility checks in `Prowl` and `NidaleePassiveHunting` (`NidaleeSpells.cs:450,512`).
  - [ ] Track `JavelinOrigin` per missile instance instead of per-champion static dict (`NidaleeSpells.cs:18,113,125`), and clean up static dicts on disconnect.
  - [ ] Scale `ReducePounceCooldown` with CDR (`1.5f * (1f + GetPercentCooldownMod(nidalee))`) (`NidaleeSpells.cs:52,403,780,817`).
  - [ ] Store and remove `Nidalee_Base_W_TC_Green.troy` on trap spring/expiry (`NidaleeSpells.cs:550`).
  - [ ] Add `+75` attack range, dodge/miss guard, and expiry CD start to Cougar Takedown.
  - [ ] Add `GetCanMove(owner)` check and confirm wall-hop behavior for `Pounce` (`NidaleeSpells.cs:350`).

---

### [ ] Nocturne (`Nocturne`)

- **Files:** 1 file, 727 lines (`Nocturne/NocturneSpells.cs`)
- **Overview:** Full 4.20 kit with accurate `.ini` values and valid `.troy` particles. Several real bugs: E deals 5 ticks (125% damage) instead of 4 and has no tether beam particle; W `OnPreDamage` blocks all damage types during the brief `willRemove` window; R dash lacks knockup/knockback/flee/polymorph immunity and has no timeout-impact fallback; Q shares `lastTrailPos` across casts and leaks `DuskTrails`.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `7f330784`, `60422279`.
  - Still open: R's near sight is not blocked by a spell shield; unverified; Fear movement cannot be tested headless (the lab pauses AI).
  - Play-test: (1) With W up take a basic attack, then a spell: the attack hurts, the spell does not, and he gains attack speed; (2) E someone for 2 seconds: they must run away.
  - Check in the game client: tether beam between the two units; feared target's movement; W block effect.
  - Audit claims below that testing or code reading disproved: E deals 5 ticks (measured 4); Q shared lastTrailPos matters (casts cannot overlap); the audit missed that Q hit nothing.
- [x] **Passive — Umbra Blades (`CharScriptNocturne`, `NocturneUmbraBlades`, `NocturneUmbraBladesAttack`):** Matches `1.2x total AD` AoE (`360f`), `10/18/26` heal/target (lvl 1/7/13), 10s CD with -1s per AA. Minor: doesn't skip wards (only `IsBuilding`), doesn't check `owner.Stats.IsDead` inside `OnHitUnit`.
- [x] **Q — Duskbringer (`NocturneDuskbringer`, `NocturneDuskbringerTrail`, `NocturneDuskbringerHaste`):** Damage (`60-240 + 0.75 bonus AD`), trail haste (`15-35% MS`, `15-55 AD`, ghosting, 5s) match `NocturneDuskbringer.ini`. **Bugs:** `private Vector3 lastTrailPos;` (`NocturneSpells.cs:138`) is a `SpellScript` instance field shared across overlapping Q casts; `NocturneKit.DuskTrails` (`NocturneSpells.cs:30`) is a static `Dictionary` never cleaned up; `NocturneDuskbringerHaste.OnDeactivate` calls global `SetGhosted(owner, false)` (`NocturneSpells.cs:358`).
- [x] **W — Shroud of Darkness (`NocturneShroudofDarkness`):** Passive AS (`20-40%`) and doubled AS on block (`5s`) match `.ini`. **Bugs:** `OnPreDamage` (`NocturneSpells.cs:388`) zeros **all** incoming damage (including auto-attacks/DoTs) while `willRemove == true` until the next `OnUpdateStats` tick clears the buff; no VFX plays when blocking a spell; `willRemove` flipped in `OnBeingSpellHit` (`NocturneSpells.cs:406`) may not block the triggering spell's own immediate damage.
- [x] **E — Unspeakable Horror (`NocturneUnspeakableHorror`, `NocturneUnspeakableHorrorFear`):** Numbers match `NocturneUnspeakableHorror.ini` (`50-250 + 1.0 AP`, `1-2s` fear, `2s` tether). **Bugs:** deals `totalDamage / 4f` immediately in `OnActivate` (`NocturneSpells.cs:460-461`) **and** every `0.5s` in `OnUpdateActions` (`NocturneSpells.cs:477-478`) — up to **5 ticks (125% damage)** over 2s; **missing tether beam VFX** (`NocturneUnspeakableHorror_tar.troy` only); uses `BuffType.FEAR`/`SetFeared` (global flag reset on deactivate) instead of Patch 4.3+ flee behavior; break range hardcoded to `525f` (vs 4.20's `465` tether break).
- [x] **R — Paranoia (`NocturneParanoia`, `NocturneParanoia2`, `NocturneParanoiaDash`):** Matches `180/140/100s` CD, `2000/2750/3500` range, `150/250/350 + 1.2 bonus AD`, 4s nearsight. **Bugs:** `NocturneParanoiaDash.OnAllowAdd` (`NocturneSpells.cs:587`) omits `BuffType.KNOCKUP`, `BuffType.KNOCKBACK`, `BuffType.FLEE`, and `BuffType.POLYMORPH`; dash re-targets every `0.1s` (`NocturneSpells.cs:598,625`) with no leash/cancel if victim teleports/recalls (times out at 4s with zero damage); `NocturneParanoiaTarget` uses global `SetNearSight(owner, true/false)`; shared ally-vision removal not implemented (engine limitation).
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Nocturne` still exists (overridden). All `.troy` particles exist in `ContentCache`.
- **Pending To-Do:**
  - [x] Cap `NocturneUnspeakableHorror` at 4 ticks (remove immediate tick or track tick count) (`NocturneSpells.cs:460-478`), add tether beam particle, and verify 465 vs 525 leash range.
  - [x] Add `BuffType.KNOCKUP`, `KNOCKBACK`, `FLEE`, `POLYMORPH` to `NocturneParanoiaDash.OnAllowAdd` (`NocturneSpells.cs:587`).
  - [x] Fix `NocturneShroudofDarkness.OnPreDamage` (`NocturneSpells.cs:388`) so it doesn't zero non-spell damage during `willRemove`, and add spell-block VFX.
  - [x] Track `lastTrailPos` per missile instead of `SpellScript` field (`NocturneSpells.cs:138`) and clean up `DuskTrails` (`NocturneSpells.cs:30`) on disconnect.
  - [x] Skip wards in `CharScriptNocturne.OnHitUnit` Umbra Blades check (`NocturneSpells.cs:698`).

---

### [ ] Nunu (`Nunu`)

- **Files:** 5 files, 580 lines (`Nunu/CharScriptNunu.cs`, `NunuQ.cs`, `NunuW.cs`, `NunuE.cs`, `NunuR.cs`)
- **Overview:** Clean split structure reading from 4.20 `.ini` data; all four spell numbers and `AbsoluteZero2` recast swap match Patch 4.20 (including `ApplyDamage`'s `spellDamageRatio` argument on R, verified in `Functions.cs:594`). Real issues: **missing particle `Consume_tar.troy`** (real file is `yeti_Consume_tar.troy`), Visionary counts dodged/missed autos, Consume's `Other` buff procs on turrets/buildings, and E passes a latent `physicalDamageRatio: 1`.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `850e4fcc`.
  - Still open: Engine: killing Nunu during R with the lab's kill command throws an error; a death by a real attack works.
  - Play-test: (1) Hold R for the full time, then try stopping it early: less damage; (2) Q on a minion heals Nunu; (3) E slows the target.
  - Check in the game client: Consume target particle yeti_Consume_tar.troy; R channel visuals.
  - Audit claims below that testing or code reading disproved: P: ManaCostIncrease overwrite has no practical effect (nothing else changes Nunu's costs); left as is.
- [x] **Passive — Visionary (`CharScriptNunu.cs`, `Visionary_Counter`, `Visionary`):** Free spell after 5 AAs, skips `AbsoluteZero2`. **Bugs:** `OnHitUnit` (`CharScriptNunu.cs:14`) doesn't guard `HitResult.HIT_Dodge`/`HIT_Miss` (blinded/missed autos grant stacks); `ApplyFreeSpellCosts` / `OnDeactivate` (`CharScriptNunu.cs:83-116`) unconditionally overwrite `ManaCostIncrease` via `SetPARCostInc(..., 0)` (could clobber other cost modifiers).
- [x] **Q — Consume (`NunuQ.cs`):** True damage `400-1000`, heal `70-250 + 0.75 AP`, and Well Fed monster-family buffs (`120-240s`, including Scuttle Crab/Gromp/Krug/Razorbeak) match `Consume.ini`. **Bugs:** **`Consume_tar.troy` (`NunuQ.cs:23`) is missing from `ContentCache.json`** (actual asset is **`yeti_Consume_tar.troy`**); `NunuQBuffOther.OnDealDamage` (`NunuQ.cs:152`) doesn't exclude `BaseTurret`/`ObjBuilding` (procs +1% max HP magic dmg on structures); `NunuQBuffElemental` increases max HP 10% without healing/preserving current HP proportionally.
- [x] **W — Blood Boil (`NunuW.cs`):** Clean, reads `25-45% AS`, `8-12% MS`, `12s` duration straight from `BloodBoil.ini`. No substantive bugs found.
- [x] **E — Ice Blast (`NunuE.cs`):** Reads `85-275 (+1.0 AP)`, `20-60%` MS slow, `25%` AS slow, `3s` duration from `IceBlast.ini`. **Bug:** passes `physicalDamageRatio: 1` (`NunuE.cs:38`) to `ApplyDamage(..., 1, 1, 1, ...)` — currently ignored for `DAMAGE_SOURCE_SPELL` (`Functions.cs:591`), but a latent bug if `ApplyDamage` ever changes.
- [x] **R — Absolute Zero (`NunuR.cs`, `AbsoluteZero`, `AbsoluteZero2`):** Linear partial-channel scaling (`12.5%` → `100%` of `625/875/1125 + 2.5 AP`), `50%` MS / `25%` AS slow, `AbsoluteZero2` early recast and remaining-CD handoff all work properly. Note: `AoERadius = 650f` (`NunuR.cs:25,125`) matches real 4.20 while `AbsoluteZero.ini` has `CastRadius=550`. Minor: unused instance field `rCooldownEndTime` (`NunuR.cs:27`).
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Nunu` still exists (overridden). No static mutable state leaks.
- **Pending To-Do:**
  - [x] Fix missing particle `Consume_tar.troy` → `yeti_Consume_tar.troy` (`NunuQ.cs:23`).
  - [x] Guard `NunuQBuffOther.OnDealDamage` against `BaseTurret`/`ObjBuilding` (`NunuQ.cs:152`).
  - [x] Ignore `HIT_Dodge` and `HIT_Miss` in `CharScriptNunu.OnHitUnit` (`CharScriptNunu.cs:14`).
  - [x] Change `ApplyDamage(..., 1, 1, 1, ...)` to `physicalDamageRatio: 0` in `NunuE.cs:38`.
  - [x] Remove unused `rCooldownEndTime` field in `Spells.AbsoluteZero` (`NunuR.cs:27`).

---

### [ ] Olaf (`Olaf`)

- **Files:** 1 file, 768 lines (`Olaf/OlafSpells.cs`)
- **Overview:** Deliberate **custom rework** on top of 4.20 base stats: Q stays grounded and swaps slot 0 to `OlafAxeRecall` for free recall (confirmed in-game; `OLAF_RECALL` test switches removed in `172471eb`), E dropped the stuck `olaf_recklessStrike_cas.troy` axe (`07352ef0`) and spawns `olaf_recklessSwing_tar_02.troy` + `olaf_recklessSwing_tar.troy` (`OlafSpells.cs:435-438`), and R adds a 6-strike lightning storm. Good state hygiene (`ConditionalWeakTable`). Remaining items: HP self-cost subtracts from `TotalHeal` stats, and W `OnHeal` misses HP5 regen.
- **Status:** Solid baseline (custom rework; Q recall confirmed in-game)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 8).** Tested headless; no separate review. Commits: `7b709577`.
  - Still open: Vicious Strikes does not raise natural health regeneration (it did in 4.20).
  - Play-test: (1) Throw Q, press Q again: the axe visibly shakes for a second before it returns; (2) Walk onto the shaking axe: he picks it up; (3) E: the lightning shows and hurts the target.
- [x] **Passive — Berserker Rage (`OlafBerzerkerRage`):** `+1%` AS per `1%` missing HP — matches 4.20.
- [x] **Q — Undertow (`OlafAxeThrowCast`, `OlafAxeRecall`, `OlafAxeThrow`, `OlafAxePickup`):** Matches `70-250 + 1.0 bonus AD`, `29-45%` slow (`1.5-2.5s` by distance), `4.5s` refund, custom grounded-axe recall (`60%` dmg, no slow) via `SwapQ` to `OlafAxeRecall` (client data generated by `OlafClientFiles.cs`), plus watchdog (`OlafKit.Watch`). Confirmed in-game and `OLAF_RECALL` test switches removed in `172471eb`.
- [ ] **W — Vicious Strikes (`OlafFrenziedStrikes`):** Matches `40-80% AS`, `9-21%` lifesteal, `+1%` healing per `2%` missing HP, `6s`. **Gap:** `AttackableUnit.cs:595` skips `OnHeal` for `AddHealthType.RGEN`, so W does not amplify HP5 regeneration (real 4.20 amplified all healing including regen).
- [ ] **E — Reckless Swing (`OlafRecklessStrike`):** True damage (`70-250 + 0.4 total AD`), `30%` HP cost clamped to leave 1 HP and refunded on kill, `-1s` CD per AA in `CharScriptOlaf.OnHitUnit`. Current disk code spawns `olaf_recklessSwing_tar_02.troy` + `olaf_recklessSwing_tar.troy` (`OlafSpells.cs:435-438`; note `olaf_recklessStrike_cas.troy` is commented out as never expiring). **Minor bug:** `IncHealth(owner, -actualCost, owner)` (`OlafSpells.cs:431`) hits `Champion.cs:560` and subtracts the HP cost from `ChampionStatistics.TotalHeal`. No `owner.Stats.IsDead` guard before spending HP.
- [x] **R — Ragnarok (`OlafRagnarok`):** Passive `+10/20/30` Armor & MR while inactive, cleanses 12 disable types, `OnAllowAdd` blocks 14 CC types (incl. `FLEE`, `POLYMORPH`, `KNOCKUP`, `KNOCKBACK`), `+40/60/80 AD` for `6s`. Custom storm: 6 strikes at 1s intervals (`t=0..5s`), 3 targets in 500 radius, `25/40/55 + 0.2 bonus AD` magic dmg with `StaticField_nova.troy` / `StaticField_tar.troy` (both exist in `ContentCache`).
- **Extras / Cross-Cutting:** Uses `ConditionalWeakTable<ObjAIBase, AxeState>` (`OlafSpells.cs:67`) — no leak. `CBProject-Converted/Characters/Olaf` still exists (overridden). Note the file on disk was recently updated to 768 lines (adding `olaf_recklessSwing_tar_02.troy` on `OlafSpells.cs:435`).
- **Pending To-Do:**
  - [ ] Verify E `olaf_recklessSwing_tar_02.troy` lightning VFX in the actual game client.
  - [x] Remove temporary `OLAF_RECALL` / `Aimed` test switch (done in `172471eb`; `OlafAxeRecall` confirmed in-game).
  - [ ] Stop `IncHealth(owner, -actualCost, owner)` from deducting from `TotalHeal` stats (`OlafSpells.cs:431`, `Champion.cs:560`).
  - [ ] Allow W `OnHeal` bonus to apply to HP5 regen if engine support is added.

---

### [ ] Orianna (`Orianna`)

- **Files:** 1 file, 701 lines (`Orianna/OriannaSpells.cs`)
- **Overview:** Complete 4.20 kit numbers, ball tracking with `1125` leash, and all `.troy` particles exist. Major implementation shortcut: Q and E bypass real missile collision in favor of wide segment checks (`135f`/`115f` vs `.ini` `LineWidth=80`), Q snaps `GroundPos` to the destination immediately (allowing instant W/R at destination while Q is mid-flight), E spawns no missile VFX, R indicator doesn't follow moving carriers, and `OriannaKit.States` leaks `ObjAIBase`/`EffectEmitter` references.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `0359a786`, `fa357071`.
  - Play-test: (1) Put the ball on an ally, let the ally die, then use W: it must go off where the ally fell; (2) R on Sivir with her shield up: no damage and no pull.
  - Check in the game client: Ball missile visuals for Q and E, E flight missile (OrianaRedact); Shockwave indicator on the carrier; Red Dissonance field for enemies.
  - Audit claims below that testing or code reading disproved: 135/115 path half-widths are centre-to-centre: about LineWidth 80 plus a unit radius, so kept.
- [x] **Passive — Clockwork Windup (`CharScriptOrianna`):** Correct `10/18/26/34/42/50` (lvls `1/4/7/10/13/16`) + `0.15 AP`, `+20%` per stack up to 2 (`4s` window), skips buildings (`OriannaSpells.cs:684-695`).
- [x] **Q — Command: Attack (`OrianaIzunaCommand`):** Numbers match (`60-180 + 0.5 AP`, `-10%` per hit min `40%`, `825` range, `6-3s` CD). **Bugs:** immediately writes `GroundPos = targetPos` (`OriannaSpells.cs:177`) before the ball arrives, so W/E/R fired mid-flight execute at the destination early; resolves damage via `CreateTimer` + segment distance `<= 135f` (`OriannaSpells.cs:197`, vs `.ini` `LineWidth=80` — far too wide); if Orianna dies mid-flight (`owner.Stats.IsDead`), the ball stays invisible until `OriannaBallTracker` ticks.
- [x] **W — Command: Dissonance (`OrianaDissonanceCommand`, `OrianaDissonanceField`):** Matches `70-250 + 0.7 AP`, `20-40%` decaying MS haste/slow (`2s` on `3s` field, `255` radius). **Minor:** only spawns `"OrianaDissonance_ball_green.troy"` (`OriannaSpells.cs:550`) with no enemy-team red variant.
- [x] **E — Command: Protect (`OrianaRedactCommand`, `OrianaRedactShield`, `OrianaGhost`):** Passive `+10-30` Armor/MR, shield `80-240 + 0.4 AP` (`4s`), path dmg `60-180 + 0.3 AP` match `.ini`. **Bugs:** deals path damage **instantly on cast** (not synced to flight) with `<= 115f` half-width (`OriannaSpells.cs:318`, vs `.ini` `LineWidth=80`); never casts `OrianaRedact` (`ExtraSpell3`) so no flight VFX appears; if target ally dies mid-flight, ball stays detached until tracker runs.
- [x] **R — Command: Shockwave (`OrianaDetonateCommand`, `OrianaDetonateKnockup`):** `0.5s` delay, `150-300 + 0.7 AP`, `410` radius, pull + `0.75s` knockup match 4.20. **Bugs:** `OrianaVacuumIndicator.troy` (`OriannaSpells.cs:368`) is placed at static `indicatorPos` and doesn't follow a moving carrier; `OrianaDetonateKnockup` writes global `SetCanMove/Cast/Attack` (`OriannaSpells.cs:645-652`).
- **Extras / Cross-Cutting:** `OriannaKit.States` (`OriannaSpells.cs:39`) is a static `Dictionary<uint, State>` holding `ObjAIBase Carrier` and `EffectEmitter GroundBallFx` references, never cleared on disconnect. Unused stubs `OrianaIzuna`, `OrianaDissonanceWave`, `OrianaRedact`, `OrianaReturn`. Not in `CBProject-Converted`.
- **Pending To-Do:**
  - [x] Track in-flight ball position during Q/E so W/E/R cannot teleport/detonate early at `targetPos` (`OriannaSpells.cs:177`), and handle caster death mid-flight.
  - [x] Tighten Q and E path half-widths (`135f` at `:197`, `115f` at `:318`) toward `LineWidth=80` (40-80f half-width) and sync E path damage + `OrianaRedact` missile VFX to travel time.
  - [x] Attach `OrianaVacuumIndicator.troy` to the carrier when the ball is on a champion (`OriannaSpells.cs:368`).
  - [x] Add enemy-team red particle variant for `OrianaDissonanceField` (`OriannaSpells.cs:550`).
  - [ ] Replace `OriannaKit.States` `Dictionary` with `ConditionalWeakTable` (`OriannaSpells.cs:39`).

---

### [ ] Pantheon (`Pantheon`)

- **Files:** 1 file, 615 lines (`Pantheon/PantheonSpells.cs`)
- **Overview:** Faithful port using 4.20 `.ini` values (note `.ini` has `Q Coefficient=1.3` and `E Coefficient=0.5`, slightly below historical 4.20 wiki values `1.4`/`0.6`). Real bugs: Passive Aegis blocks lane minion autos, E passive `OnPreDealDamage` overwrites total AA damage (breaking Sheen/IE and triggering on structures), R can leave Q/W/E permanently sealed if `PantheonRFall` fails to start channeling, `PantheonRFall` lacks landing VFX and range clamping, and E lacks cone VFX.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Aegis Protection (`PantheonpassiveCounter`, `PantheonpassiveShield`):** **Bug:** `OnBeingHit` (`PantheonSpells.cs:474`) blocks **any** `DAMAGE_SOURCE_ATTACK`, including melee/caster lane minions — in 4.20 it only blocks champions, turrets, siege/super minions, and large monsters (attacks ≥40 dmg).
- [x] **Q — Spear Shot (`PantheonQ`):** Uses `PantheonQ.ini` (`65-225 + 1.3 bonus AD`, `4s` CD, `45` mana) and `1.5x` execute below 15% HP when `PantheonEpassive` is present (`PantheonSpells.cs:29`). Minor: `hitResult = HitResult.HIT_Critical` is cosmetic only (`ApplyDamage` ignores `hitResult`).
- [x] **W — Aegis of Zeonia (`PantheonW`, `PantheonWLeap`):** `50-150 + 1.0 AP`, `1s` stun, grants Aegis shield on landing. Minor: no `target == null || IsDead` guard before leaping. `CreateTimer` fallback (`PantheonSpells.cs:90`) is properly guarded by `landed`.
- [ ] **E — Heartseeker Strike (`PantheonE`, `PantheonEChannel`, `PantheonEpassive`):** 3 strikes over 0.75s, `13-53 + 0.5 bonus AD` (from `PantheonE.ini`), `2x` vs champions. **Bugs:** `PantheonEpassive.OnPreDealDamage` (`PantheonSpells.cs:412`) sets `damageAmount = GetTotalAttackDamage(owner) * 2f`, overwriting Sheen/Trinity/on-hit bonuses, ignoring Infinity Edge (2.5x), and triggering on turrets/buildings; no cone attack VFX on `PantheonEChannel`.
- [ ] **R — Grand Skyfall (`PantheonRJump`, `PantheonRFall`, `PantheonSkyfallSlow`):** 2s jump + 1.5s fall, `400/700/1000 + 1.0 AP` max (`50%` at outer `700`), `35%` slow `1s`, cancel sets `30s` CD and refunds `Effect3Amount=50` mana (`PantheonSpells.cs:240`). **Bugs:** `PantheonKit.SealBasics(owner, true)` (`PantheonSpells.cs:225`) is only undone in `PantheonRJump.ChannelingCancelStop` or `PantheonRFall` stop callbacks (`:238,270,277`) — if `PantheonRFall` fails to start channeling (e.g. interrupted between Jump and Fall), Q/W/E stay **permanently sealed**; `landPos` (`PantheonSpells.cs:261`) is not clamped to 5500 range; missing landing ring indicator and impact VFX on `PantheonRFall`.
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Pantheon` still exists (overridden). All referenced `.troy` particles exist. No static mutable state leaks.
- **Pending To-Do:**
  - [ ] Restrict `PantheonpassiveShield.OnBeingHit` (`PantheonSpells.cs:474`) to champions, turrets, siege/super minions, and large monsters (not caster/melee lane minions).
  - [ ] Fix `PantheonEpassive.OnPreDealDamage` (`PantheonSpells.cs:412`) to multiply/crit cleanly (skip buildings, preserve on-hit bonuses, respect IE).
  - [ ] Unseal Q/W/E safely if `PantheonRFall` never starts channeling (`PantheonSpells.cs:225,270,277`), and clamp `landPos` to 5500 (`PantheonSpells.cs:261`).
  - [ ] Add Heartseeker Strike cone VFX and Grand Skyfall landing ring/impact VFX.
  - [ ] Verify whether `PantheonQ.ini` (`Coefficient=1.3`) and `PantheonE.ini` (`Coefficient=0.5`) match desired 4.20 values (vs 1.4/0.6).

---

### [ ] Poppy (`Poppy`)

- **Files:** 1 file, 578 lines (`Poppy/PoppySpells.cs`)
- **Overview:** Very clean implementation of old 4.20 Poppy matching all four `.ini` files and valid `.troy` particles, using `ApiEventManager.OnPreTakeDamage` with proper unsubscribe. Bugs: Q and W fail to ignore `HIT_Dodge`/`HIT_Miss`, E dashes to a frozen cast-time position with no `OnMoveFailure` cleanup (can whiff on moving targets), and `CharScriptPoppy` omits `ChampionChampionDelta`/`APBonusDamageToTowers`/`OnDisconnect`.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Valiant Fighter (`PoppyValiantFighter`):** Halves non-true, non-structure post-mitigation damage above 10% current HP (`PoppySpells.cs:142-150`). Clean unsubscribe on deactivate.
- [ ] **Q — Devastating Blow (`PoppyDevastatingBlow`):** Correct magic conversion (`20-100 + 8% target max HP` capped `75-375`, `+1.0 total AD + 0.6 AP`), skips buildings. **Bugs:** `OnHitUnit` (`PoppySpells.cs:208`) doesn't check `HitResult.HIT_Dodge`/`HIT_Miss` (consumed on dodged/missed attacks); CD starts on cast instead of on hit (matches neither Nasus Q nor classic Poppy Q delay).
- [ ] **W — Paragon of Demacia (`PoppyParagonManager`, `PoppyParagonStats`, `PoppyParagonSpeed`):** `+1.5-3.5` AD & Armor × 10 stacks (`5s`), active grants 10 stacks + `17-25%` MS. **Bug:** `OnHitUnit` and `OnBeingHit` (`PoppySpells.cs:241,246`) don't ignore `HIT_Dodge`/`HIT_Miss`.
- [ ] **E — Heroic Charge (`PoppyHeroicCharge`, `PoppyHeroicChargeDash`):** `50-150 + 0.4 AP`, wall slam `75-275 + 0.4 AP` + `1.5s` stun, `IsPathable` raycast over `300f` (`PoppySpells.cs:334,430-433`). **Bugs:** dash target position is frozen at cast time (moving targets can easily evade beyond `220f`); no `OnMoveFailure` override (`PoppySpells.cs:392` only overrides `OnMoveSuccess`), so interrupted dashes linger until 1s expiry; `Move(chargeTarget, ...)` has no unstoppable/CC-immunity check.
- [x] **R — Diplomatic Immunity (`PoppyDiplomaticImmunity`, `PoppyDITarget`):** `6/7/8s`, `+20/30/40%` all damage vs marked target, damage & CC immunity from all others, ends if target dies (`PoppySpells.cs:499-558`). Clean unsubscribe.
- **Extras / Cross-Cutting:** `CharScriptPoppy` omits `ChampionChampionDelta`, `APBonusDamageToTowers`, and `OnDisconnect`. `CBProject-Converted/Characters/Poppy` still exists (overridden). No static state leaks; all `.troy` assets exist.
- **Pending To-Do:**
  - [ ] Ignore `HIT_Dodge` and `HIT_Miss` in `PoppyDevastatingBlow.OnHitUnit` (`PoppySpells.cs:208`) and `PoppyParagonManager` (`PoppySpells.cs:241,246`).
  - [ ] Track moving target (or follow-up re-target) and add `OnMoveFailure` cleanup in `PoppyHeroicChargeDash` (`PoppySpells.cs:392`).
  - [ ] Add `ChampionChampionDelta`, `APBonusDamageToTowers`, and `OnDisconnect` to `CharScriptPoppy`.

---

### [ ] Quinn (`Quinn`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `133` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Quinn/Spells/` · 4 `ExtraSpells` · 17 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Alt form `QuinnValor` exists in `GameClient/DATA/Characters/` — requires Quinn + Valor Q/E kits, W vision pulse, and Tag Team / Skystrike (`QuinnRFinale`).
- [ ] **Passive — Harrier (`QuinnPassive`):** Not implemented. Valor periodically marks enemies as Vulnerable. Quinn's first basic attack against Vulnerable targets will deal bonus physical damage.
- [ ] **Q — Blinding Assault (`QuinnQ`):** Not implemented (CD `11/10/9/8/7`, Cost `50/55/60/65/70`, Range `10000`).
- [ ] **W — Heightened Senses (`QuinnW`):** Not implemented (CD `50/45/40/35/30`, Cost `0/0/0/0/0`, Range `2500`).
- [ ] **E — Vault (`QuinnE`):** Not implemented (CD `12/11/10/9/8`, Cost `50/50/50/50/50`, Range `725`).
- [ ] **R — Tag Team (`QuinnR`):** Not implemented (CD `140/110/80`, Cost `100/100/100`, Range `650`).
- [ ] **Valor Form (`QuinnValor`):** Not implemented (Valor Q/E + Tag Team speed + Skystrike finale).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `QuinnWTimingMissile`, `QuinnWEnhanced`, `QuinnQMissile`, `QuinnRFinale`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Quinn/Spells/`.
  - [ ] Implement `CharScriptQuinn` + Passive (`Harrier`).
  - [ ] Implement Q (`QuinnQ`), W (`QuinnW`), E (`QuinnE`), and R (`QuinnR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Quinn"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Rammus (`Rammus`)

- **Files:** 1 file, 500 lines (`Rammus/RammusSpells.cs`)
- **Overview:** Matches all four 4.20 `.ini` files with valid `RammusPB`/`RammusDBC` models and `.troy` particles, plus proper Tremors tower damage and W cancel swap. Bugs: Q self-roots Rammus on impact, unconditionally unseals W/E/R on deactivate, and leaves `PowerballHit.troy` non-auto-removing; W reflects on dodges/misses/allies and uses `DAMAGE_SOURCE_SPELLAOE`.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `11f69b19`, `c9f6ac1c`.
  - Play-test: (1) Roll into an enemy with Q: short push, then they can move; (2) Use W, cancel it early: it must be on cooldown; (3) R next to a tower: it takes damage.
  - Check in the game client: Powerball collision feel and model swap; W toggle visuals.
  - Audit claims below that testing or code reading disproved: R does not fire a 9th pulse: 8 pulses measured; PowerballHit.troy has a 0.5 s lifetime, it does not persist.
- [x] **Passive — Spiked Shell (`SpikedShell`):** Converts `25%` of total Armor to bonus AD. Matches 4.20.
- [x] **Q — Powerball (`PowerBall`, `PowerBallSlow`, `PowerballStun`):** `100-300 + 1.0 AP`, `20-40%` slow (`3s`), starts `3%` MS ramping `+5%` per `0.25s`, `7s` duration. **Bugs:** calls `ApplyRoot(attacker, owner, 0.5f)` on Rammus himself on collision (`RammusSpells.cs:217`); `OnActivate` only seals slot 2 (E, `:162`) but `OnDeactivate` unconditionally unseals slots 1, 2, and 3 (`:178-180`); `ExecutePeriodically(0.25f, ref rampTimer, false)` runs inside `OnUpdateStats()` (`:186`, tick-rate sensitive); `PowerballHit.troy` (`:221`) spawned with `autoRemove: false`; `PowerballStun` uses global `SetCanAttack/Cast/Move`.
- [x] **W — Defensive Ball Curl (`DefensiveBallCurl`, `DefensiveBallCurlCancel`):** `+40-120` Armor/MR, `15-55 + 10% Armor` reflect (`6s`), remaining CD computed from `lifeTime` (`TimeElapsed`) on cancel swap. **Bugs:** `OnBeingHit` (`RammusSpells.cs:359`) doesn't guard `HIT_Dodge`/`HIT_Miss`, `attacker.Team == owner.Team`, or `ObjBuilding`; uses `DamageSource.DAMAGE_SOURCE_SPELLAOE` (`:367`) instead of `DAMAGE_SOURCE_PROC` (triggers spell vamp).
- [x] **E — Puncturing Taunt (`PuncturingTaunt`, `PuncturingTauntArmorDebuff`):** `1.25-2.25s` taunt and `-5` to `-25` Armor shred match `.ini`. Minor: `OnDeactivate` calls `SpellBuffRemove(owner, "Taunt", attacker)` (`RammusSpells.cs:390`).
- [x] **R — Tremors (`Tremors2`):** `65/130/195 + 0.3 AP`/s for `8s`, radius `375`, damages buildings/turrets (`AffectBuildings | AffectTurrets`), cleans up `tremorsFx` on death/deactivate. Minor: immediate `Pulse()` (`RammusSpells.cs:421`) + `ExecutePeriodically(1, ...)` (`:431`) can fire a 9th tick right at `t=8.0s` before expiry.
- **Extras / Cross-Cutting:** `CBProject-Converted/Characters/Rammus` still exists (overridden). No static state leaks.
- **Pending To-Do:**
  - [x] Remove self-root `ApplyRoot(attacker, owner, 0.5f)` on Powerball impact (`RammusSpells.cs:217`).
  - [x] Only unseal slot 2 (matching `OnActivate`) in `PowerBall.OnDeactivate` (`RammusSpells.cs:178-180`), and fix `PowerballHit.troy` auto-remove (`RammusSpells.cs:221`).
  - [x] Guard `DefensiveBallCurl.OnBeingHit` against `HIT_Dodge`/`HIT_Miss`, same-team attackers, and `ObjBuilding` (`RammusSpells.cs:359`), and change `DamageSource` to `DAMAGE_SOURCE_PROC` (`:367`).
  - [x] Cap `Tremors2` at 8 pulses (`RammusSpells.cs:421-433`).

---

### [ ] Renekton (`Renekton`)

- **Files:** 1 file, 539 lines (`Renekton/RenektonSpells.cs`)
- **Overview:** Complete 4.20 kit numbers (uses `PARType=Rage` matching `Renekton.ini`, overrides stale `RenektonCleave.ini` `Coefficient=0.45` with real `0.8`/`1.2`), all `.troy` particles exist. Major gameplay bugs: W condenses 2/3 strikes into a single hit (breaking on-hit procs like BotRK/Hydra), Q heals off pre-mitigation damage (and empowered champ heal is kept at 20% rather than verifying 4.20's scaling), E deals instant segment damage on cast with a 3x-too-wide `150f` half-width, and `RenektonKit.States` leaks.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Reign of Anger (`RenektonPassive`, `CharScriptRenekton`):** `+5 Fury/AA`, `+50%` below 50% HP, decays `5/s` after `12s` OOC. Minor: `OnHitUnit` (`RenektonSpells.cs:527`) grants Fury on wards; `States` static `Dictionary` (`RenektonSpells.cs:29`) never cleaned up.
- [ ] **Q — Cull the Meek (`RenektonCleave`):** Normal `60-180 + 0.8 bonus AD` (cap `50-150`), Fury `90-270 + 1.2 bonus AD` (cap `150-450`), `5%/10%` non-champ heal, `+5` Fury/target (cap 25). **Bug:** `totalHeal += damage * ...` (`RenektonSpells.cs:133`) computes heal from **pre-mitigation** `damage` instead of actual damage dealt (major over-heal vs armor); verify empowered champ heal (`champHealPct = 0.20f` at `:118` — stays 20% in both forms vs Patch 4.20 tooltip wording).
- [ ] **W — Ruthless Predator (`RenektonPreExecute`, `RenektonWStun`):** Numbers match (`10-90 + 1.5 total AD` / `0.75s` stun; Fury `15-135 + 2.25 total AD` / `1.5s` stun). **Bug:** replaces `damageAmount` with one big hit (`RenektonSpells.cs:394`) instead of 2 or 3 separate strikes — **fails to apply on-hit effects 2x/3x** as 4.20 specifies. `RenektonWStun` uses global `SetStunned`. Unused stubs `RenektonExecute`, `RenektonSuperExecute`, `RenektonExecuteAttack`.
- [ ] **E — Slice and Dice (`RenektonSliceAndDice`, `RenektonDice`, `RenektonSliceAndDiceTimer`, `RenektonSliceAndDiceShred`):** Numbers match (`30-150 + 0.9 bonus AD`, Fury Dice `45-225 + 1.35 bonus AD` + `15-35%` armor shred for 4s, CD `18-14s`). **Bugs:** deals segment damage instantly on cast (not synced to dash) with `150f` half-width (vs `.ini` `LineWidth=50`, 3x too wide); `RenektonSliceAndDiceTimer.OnDeactivate` (`RenektonSpells.cs:440`) only calls `RestoreSlice` when `expired == true` (if ever dispelled, slot stays stuck on Dice).
- [x] **R — Dominus (`RenektonReignOfTheTyrant`):** `+200/400/800` HP, `30/60/120 + 0.1 AP`/s magic aura (`375f`), `+5` Fury/s, `15s`. Matches 4.20.
- **Extras / Cross-Cutting:** Uses `PrimaryAbilityResourceType.MANA` as dummy arg to `GetHealthPercent` (harmless since engine ignores PAR arg there). `CBProject-Converted/Characters/Renekton` still exists (overridden).
- **Pending To-Do:**
  - [ ] Compute `RenektonCleave` healing from actual post-mitigation damage dealt (`RenektonSpells.cs:133`), and confirm 4.20 empowered champion heal % (`:118`).
  - [ ] Split `RenektonPreExecute` into 2 (normal) / 3 (empowered) hits so on-hit effects trigger properly (`RenektonSpells.cs:394`).
  - [ ] Tighten E dash hit half-width from `150f` toward `LineWidth=50` and sync damage to dash travel (`RenektonSpells.cs:240` area).
  - [ ] Call `RestoreSlice` unconditionally in `RenektonSliceAndDiceTimer.OnDeactivate` (`RenektonSpells.cs:440`).
  - [ ] Replace `RenektonKit.States` `Dictionary` with `ConditionalWeakTable` (`RenektonSpells.cs:29`) and skip wards for Fury gain (`:527`).

---

### [ ] Rengar (`Rengar`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `107` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Rengar/Spells/` · 3 `ExtraSpells` · 15 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. Ferocity 5-stack resource + empowered Q/W/E, brush-leap passive, Bonetooth Necklace stacks, and Thrill of the Hunt stealth/reveal.
- [ ] **Passive — Unseen Predator (`RengarPassive`):** Not implemented. While in brush or stealth Rengar will leap at the target when using his basic attack.Rengar builds 1 point of Ferocity with each ability he uses on enemies. When reaching 5 points of Ferocity, Rengar's next ability be...
- [ ] **Q — Savagery (`RengarQ`):** Not implemented (CD `10`, Cost `0/0/0/0/0`, Range `300`).
- [ ] **W — Battle Roar (`RengarW`):** Not implemented (CD `0.5`, Cost `0/0/0/0/0`, Range `400`).
- [ ] **E — Bola Strike (`RengarE`):** Not implemented (CD `0.5`, Cost `0/0/0/0/0`, Range `10000`).
- [ ] **R — Thrill of the Hunt (`RengarR`):** Not implemented (CD `11`, Cost `0/0/0/0/0`, Range `2000`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `RengarPassiveBuffDash`, `RengarEFinal`, `RengarEFinalMAX`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Rengar/Spells/`.
  - [ ] Implement `CharScriptRengar` + Passive (`Unseen Predator`).
  - [ ] Implement Q (`RengarQ`), W (`RengarW`), E (`RengarE`), and R (`RengarR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Rengar"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Riven (`Riven`)

- **Files:** 1 file, 586 lines (`Riven/RivenSpells.cs`)
- **Overview:** Complete 4.20 kit numbers, 3-cast Q with wall-hop, W/E/R1/R2 swap (`ExtraSpell1/4` match `Riven.ini`), and all `.troy` particles exist. One **critical math bug**: R1 calls `IncPercentPhysicalDamageMod(owner, 0.20f)`, which in Chronobreak only multiplies **bonus AD** instead of **total AD** (gives +0 AD with no bonus AD items!). Also Q3 slam uses a fixed `0.28s` timer instead of `OnMoveEnd`, and `RivenKit.States` leaks.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `d8e8b112`, `a25dac57`.
  - Still open: Q is ready again at once if Riven dies between two Q casts.
  - Play-test: (1) The third Q leaps and knocks enemies up; (2) Press R twice: the second press sends the wave, stronger on wounded enemies; (3) R comes back within 60 seconds.
  - Check in the game client: Q3 wall hop landing and groundwave; R2 wind-up animation.
  - Audit claims below that testing or code reading disproved: Global SetStunned in knockup/stun buffs is per-buff since the engine fix; Wind Slash wind-up is not missing: RivenIzunaBlade itself casts for 0.25s.
- [x] **Passive — Runic Blade (`RivenPassiveAABoost`, `CharScriptRiven`):** Correct 3 stacks (`5s`) and `20/25/30/35/40/45/50%` total AD at levels `1/3/6/9/12/15/18` (`0.20f + 0.05f * (lvl / 3)`, `RivenSpells.cs:579`); skips buildings.
- [x] **Q — Broken Wings (`RivenTriCleave`, `RivenTriCleaveKnockup`):** `10-90 + 40-60% total AD`, 3 casts, Q3 wall-hop (`ignoreTerrain: true`) + `0.75s` knockup, `13s` CD from Q1. **Bugs:** Q3 slam damage/knockup fires from `CreateTimer(0.28f, ...)` (`RivenSpells.cs:182`) instead of `OnMoveEnd` (triggers even if Q3 is interrupted mid-air); `RivenTriCleaveKnockup` uses global `SetStunned(owner, true/false)` (`RivenSpells.cs:461,468`).
- [x] **W — Ki Burst (`RivenMartyr`, `RivenMartyrStun`):** `50-170 + 1.0 bonus AD`, `0.75s` stun, radius `260` (`325` ult), CD `11-7s` match `RivenMartyr.ini`. Minor: `RivenMartyrStun` uses global `SetStunned` (`RivenSpells.cs:483-484`).
- [x] **E — Valor (`RivenFeint`):** Dash `325`, shield `90-210 + 1.0 bonus AD` (`1.5s`), CD `10-6s`. Clean.
- [x] **R — Blade of the Exile / Wind Slash (`RivenFengShuiEngine`, `RivenIzunaBlade`, `RivenLightsaberMissile`, `RivenLightsaberMissileSide`):** **CRITICAL BUG:** `RivenFengShuiEngine.OnUpdateStats` calls `IncPercentPhysicalDamageMod(owner, 0.20f)` (`RivenSpells.cs:535`). In `Functions.Stats.cs:35` + `Stat.cs:28`, `IncPercentBonus` **only multiplies `_flatBonus` (bonus AD)**, NOT `_totalBase + _totalBonus` (**total AD**)! With 0 bonus AD items, Riven R grants **+0 AD** instead of ~+14 AD at level 6. Wind Slash (`80/120/160 + 0.6 bonus AD` up to `3x` at `≤25% HP`, 3 fanned missiles deduped via `WindSlashHits`) matches 4.20.
- **Extras / Cross-Cutting:** `RivenKit.States` (`RivenSpells.cs:33`) is a static `Dictionary<uint, State>` never cleaned up. Passes dummy `PrimaryAbilityResourceType.MANA` to `GetHealth`/`GetMaxHealth` (`RivenSpells.cs:397`, harmless). `CBProject-Converted/Characters/Riven` still exists (overridden).
- **Pending To-Do:**
  - [x] Fix `RivenFengShuiEngine.OnUpdateStats` (`RivenSpells.cs:535`) to grant `+20%` **total AD** (e.g. `IncFlatPhysicalDamageMod(owner, 0.20f * GetTotalAttackDamage(owner))` carefully avoiding feedback/recursion, or `IncBasePercent` + `IncPercentBonus`).
  - [x] Trigger Q3 slam from `OnMoveEnd` (with interrupt handling) instead of fixed `CreateTimer(0.28f, ...)` (`RivenSpells.cs:182`).
  - [x] Replace `RivenKit.States` `Dictionary` with `ConditionalWeakTable` (`RivenSpells.cs:33`).
  - [ ] Clean up dummy `PrimaryAbilityResourceType.MANA` args (`RivenSpells.cs:397`).

---

### [ ] Rumble (`Rumble`)

- **Files:** 1 file, ~629 lines (`Server/Content/Chronobreak-Scripts/Characters/Rumble/RumbleSpells.cs`)
- **Overview:** Full Patch 4.20 kit implemented (Heat/Danger Zone/Overheat, Flamespitter cone DoT, Scrap Shield + MS, double-cast Electro Harpoon, drag-cast Equalizer). Numbers match `.ini` data, with two concrete E bugs and a minor R overlap limit.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `3993cd83`, `4e01b4bd`.
  - Still open: The spawn heat workaround was removed; the engine does it.
  - Play-test: (1) Heat starts empty and falls when you stop casting; (2) At full heat the abilities lock for a few seconds and attacks hit harder; (3) Drag R to choose the direction of the fire line.
  - Check in the game client: Overheat greys/seals abilities and allows a loaded second harpoon; Heat bar empty at game start; Equalizer visuals.
  - Audit claims below that testing or code reading disproved: E per-missile Danger Zone bug cannot happen with cooldowns on; Smoke W/R refusals are Overheat (from the lab's full Heat bar), which starts at 100 and ends after 6s at 0.
- [x] **Passive — Junkyard Titan (`RumbleHeatSystem`):** Heat gain (+20 Q/W/E1), Danger Zone threshold (>=50), 100-Heat Overheat (6s silence + `20 + 5*lvl + 0.25 AP` magic on-hit, drains ~100 Heat over 6s), and 4s/6.5s decay (10/s then 20/s) are implemented (`RumbleSpells.cs:49-65, 294-370`). Minor: `States` static dict never cleans up on game/disconnect (`RumbleSpells.cs:31`).
- [x] **Q — Flamespitter (`RumbleFlameThrower`):** Deals `75/135/195/255/315 + 1.0 AP` over 3s (12 ticks of 0.25s), half vs non-champions, +50% in Danger Zone (`RumbleSpells.cs:88-107, 372-415`). Cone uses `dot < 0.5f` (~60° half-angle) and 600 range; skips buildings.
- [x] **W — Scrap Shield (`RumbleShield`):** Shield `50/80/110/140/170 + 0.4 AP` (2s) and MS `10/15/20/25/30%` (1s), +50% in Danger Zone (`RumbleSpells.cs:119-144, 417-473`). Matches `RumbleShield.ini`.
- [x] **E — Electro Harpoon (`RumbleGrenade`):** Double-cast within 3s with 0 Heat on E2, `45/70/95/120/145 + 0.4 AP` and `15/20/25/30/35%` slow for 3s, +50% in Danger Zone (`RumbleSpells.cs:147-235`). **Bug 1:** `RumbleGrenadeMissile` reads shared `RumbleKit.For(owner).LastHarpoonDangerZone` (`RumbleSpells.cs:186, 213`) instead of per-missile state; casting E1 at 30–45 Heat (no DZ) and E2 immediately at 50+ Heat (DZ) wrongly empowers E1's in-flight missile by +50%. **Bug 2:** `RumbleGrenadeSlow` uses `BuffAddType.STACKS_AND_RENEWS` (max 2) AND multiplies `-_slowPerStack * stacks` inside `OnUpdateStats()` (`RumbleSpells.cs:227, 527-528`); because `BuffManager.UpdateStats()` runs on every stack, 2 stacks apply `-2 * slow` **twice** multiplicatively (`(1 - 2s)^2`).
- [x] **R — The Equalizer (`RumbleCarpetBomb`):** Drag-cast 1000-unit burning line (clamped to 1700 cast range, falls back to cast direction if `dragEnd == start`) dealing `130/185/240 + 0.3 AP` DPS + 35% slow for 5s (`RumbleSpells.cs:238-281, 532-607`). Minor: `RumbleCarpetBombBurn` uses `BuffAddType.STACKS_AND_OVERLAPS` with `maxStack: 1` (`RumbleSpells.cs:279-280`), silently dropping overlapping casts (e.g. URF/custom CD).
- **Extras / Cross-Cutting:** All 6 `ExtraSpell` classes defined (`RumbleFlameThrowerSpray`, `RumbleFlameThrowerSpraySuper`, `RumbleCarpetBombMissile`, `RumbleCarpetBombDummy`, `RumbleOverheatAttack`, `RumbleGrenadeMissile`). Static `States` dict (`RumbleSpells.cs:31`) never resets on disconnect/new game. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Fix `RumbleGrenadeSlow` double-multiplied slow in `RumbleSpells.cs:527-528`: apply `-_slowPerStack` per stack without multiplying by `stacks` (or switch to `REPLACE_EXISTING` / single stack count).
  - [x] Snapshot Danger Zone state per E missile instead of shared `LastHarpoonDangerZone` (`RumbleSpells.cs:28, 186, 213`).
  - [ ] Raise `maxStack` on `RumbleCarpetBombBurn` (`RumbleSpells.cs:279-280`) if overlapping casts should be allowed, and clear `RumbleKit.States` on activate/disconnect.

---

### [ ] Ryze (`Ryze`)

- **Files:** 1 file, ~376 lines (`Server/Content/Chronobreak-Scripts/Characters/Ryze/RyzeSpells.cs`)
- **Overview:** Clean, compact Patch 4.20 kit reading numbers straight from `.ini` files. Core mechanics (CDR passive, mana scaling, Rune Prison, Spell Flux chain bounce, Desperate Power AoE splash) are implemented, with minor gaps around spell shields and tooltip throttling.
- **Status:** Solid baseline
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Arcane Mastery (`ArcaneMastery`):** Casting slots 0–3 reduces other champion spell cooldowns by 1s (`RyzeSpells.cs:328-350`). Minor: `OnUpdateActions()` calls `SetSpellToolTipVar` every single tick with no `ExecutePeriodically` throttle (`RyzeSpells.cs:315-326`).
- [ ] **Q — Overload (`Overload`):** `Effect1 (40/60/80/100/120) + 0.4 AP + 6.5% max mana` + `2/4/6/8/10%` passive CDR via `Buffs.Overload` (`RyzeSpells.cs:12-28, 189-221`). Missing `BreakSpellShields`.
- [ ] **W — Rune Prison (`RunePrison`):** `0.75/1/1.25/1.5/1.75s` root + `60/95/130/165/200 + 0.6 AP + 4.5% max mana` (`RyzeSpells.cs:31-53, 223-253`). Missing `BreakSpellShields`.
- [ ] **E — Spell Flux (`SpellFlux`):** Chain missile (max 5 hits, can bounce off Ryze) dealing `50/70/90/110/130 + 0.35 AP + 1% max mana` and shredding `12/15/18/21/24` MR for 5s (`RyzeSpells.cs:56-91, 135-160, 255-274`). Missing `target == null`/`IsDead` guard in `SpellFlux.TargetExecute` (present in `SpellFluxMissile` only) and missing `BreakSpellShields`.
- [ ] **R — Desperate Power (`DesperatePower`):** Grants `15/20/25%` spell vamp and `80` flat MS for `5/6/7s`; Q/W/E trigger 50% splash in 300 radius (`RyzeSpells.cs:94-114, 171-187, 276-300`). Minor: `DesperateSplash` lacks an `IsDead` check on splashed units (`RyzeSpells.cs:179`).
- **Extras / Cross-Cutting:** Both `ExtraSpell` classes defined (`RyzeDesperatePowerAttack` legacy override, `SpellFluxMissile`). No mutable static state. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [ ] Add `BreakSpellShields(target)` to Q, W, E (`RyzeSpells.cs:22, 42, 76, 144`) and `IsDead` check in `SpellFlux.TargetExecute` and `DesperateSplash` (`RyzeSpells.cs:76, 179`).
  - [ ] Throttle `SetSpellToolTipVar` in `ArcaneMastery.OnUpdateActions` (`RyzeSpells.cs:315-326`) with `ExecutePeriodically`.

---

### [ ] Sejuani (`Sejuani`)

- **Files:** 1 file, ~602 lines (`Server/Content/Chronobreak-Scripts/Characters/Sejuani/SejuaniSpells.cs`)
- **Overview:** Patch 4.20 (3.6 rework) kit is implemented across passive, Q, W (AA empower + 4s spin), E, and R (stun on champ hit / slow at max range). Contains real bugs in passive slow-resist math, W spin pulse count, missing spell-shield breaks, and unbounded static tracking.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 7).** Reviewed. Commits: `780800ac`, `98512c76`.
  - Still open: W cannot be pressed a second time to start the flail early; 4.20 behaviour not confirmed.
  - Play-test: (1) Press R in the middle of Q: she must keep charging and stun the target; (2) W, attack, then watch the flail swing 4 times.
  - Check in the game client: W flail visuals.
  - Audit claims below that testing or code reading disproved: W does not crit: engine already crits the override attack (measured 227.3 raw at 100% crit); W 5 pulses: measured exactly 4; static FrostArmorEnd/DetonatedUltMissiles: keyed by ids, bounded per game, left as is.
- [x] **Passive — Frost (`SejuaniPassive`, `SejuaniPassiveMS`):** +10/15/20/25 Armor (levels 1/7/12/17) and stacking duration up to 8s (`SejuaniSpells.cs:36-48, 344-369`). **Bug:** slow resistance computes `baseMs = 340f + owner.Stats.MoveSpeed.FlatBonus; curMs = GetMovementSpeed(owner); IncFlatMovementSpeedMod(owner, (baseMs - curMs) * slowResist);` (`SejuaniSpells.cs:362-367`), which ignores `PercentBonus` MS items (Boots/Trinity/etc.), reads `MoveSpeed.Total` mid-recalculation (feedback loop across ticks), and re-injects flat MS that gets slowed again instead of applying proper slow resistance.
- [x] **Q — Arctic Assault (`SejuaniArcticAssault`):** 650-range dash dealing `40/70/100/130/160 + 0.4 AP + 4/6/8/10/12%` target max HP (capped at 300 vs non-champions), 0.5s stun + small knockup, stops on champion hit (`SejuaniSpells.cs:83-111, 405-464`). Missing `BreakSpellShields`.
- [ ] **W — Flail of the Northern Winds (`SejuaniNorthernWinds`):** Empowered AA (`SejuaniBasicAttackW`, `ExtraSpell5`) deals `40/60/80/100/120 + 0.3 AP` in 225 AoE and starts 4s flail spin (`80/120/160/200/240 + 0.6 AP + 10% bonus HP`); recasting starts spin early (`SejuaniSpells.cs:114-179, 466-540`). **Bug:** `SejuaniNorthernWinds.OnActivate()` calls `Pulse()` immediately (t=0), and `OnUpdateActions()` calls `Pulse()` every `1f` over a `4f` duration (`SejuaniSpells.cs:506-520`), firing up to **5 pulses (125% total damage)** if the 4s tick fires before expiry. Also `SejuaniBasicAttackW` replaces AA with raw `ApplyDamage(GetTotalAttackDamage)` (cannot crit).
- [x] **E — Permafrost (`SejuaniWintersClaw`):** Requires a Frosted enemy within 1000 range, consumes Frost, deals `60/110/160/210/260 + 0.5 AP` and slows `50/55/60/65/70%` for `1.5/1.75/2.0/2.25/2.5s` (`SejuaniSpells.cs:182-229`). Missing `BreakSpellShields`.
- [x] **R — Glacial Prison (`SejuaniGlacialPrisonStart`, `SejuaniGlacialPrison`):** Linear bola (`ExtraSpell4`) dealing `150/250/350 + 0.8 AP` in 400 radius; stuns `1.25/1.5/1.75s` on champion hit or slows 90% at max range (`SejuaniSpells.cs:232-300, 50-80`). Missing `BreakSpellShields`.
- **Extras / Cross-Cutting:** All 6 `ExtraSpell` classes defined. `SejuaniKit.FrostArmorEnd` and `SejuaniKit.DetonatedUltMissiles` (`SejuaniSpells.cs:17-18`) are public static collections never cleaned up (`DetonatedUltMissiles` grows unbounded across casts/games). All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Fix `SejuaniPassiveMS.OnUpdateStats()` (`SejuaniSpells.cs:356-368`) so slow resistance does not ignore `PercentBonus` MS or feed back via `IncFlatMovementSpeedMod`.
  - [x] Cap `SejuaniNorthernWinds` spin to exactly 4 ticks (`SejuaniSpells.cs:504-540`).
  - [x] Add `BreakSpellShields` on Q/E/R hits and prune/reset `SejuaniKit.FrostArmorEnd` & `DetonatedUltMissiles` (`SejuaniSpells.cs:17-18`).

---

### [ ] Shaco (`Shaco`)

- **Files:** 1 file, ~646 lines (`Server/Content/Chronobreak-Scripts/Characters/Shaco/ShacoSpells.cs`)
- **Overview:** Patch 4.20 kit is implemented (Backstab, Deceive, Jack In The Box, Two-Shiv Poison passive+active, Hallucinate vanish+clone+explosion). Has a phantom 15% DR on Shaco during R, an unimplemented R recast stub, additive slow stacking, and minor fidelity gaps.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `4b491519`, `383f3597`.
  - Still open: Whether R should break Deceive in 4.20 is unverified.
  - Play-test: (1) Play Shaco on the red side and let a box attack someone; (2) Use R and look from the enemy side: nothing may mark the clone.
  - Check in the game client: R recast button and clone command cursor; Q crit attack animation; Box arming and attack visuals.
  - Audit claims below that testing or code reading disproved: Verified as phantom: HallucinateFull E3=15 is passed but unused by Riot's script and no patch note gives Shaco damage reduction (removed).
- [x] **Passive — Backstab (`Backstab`):** +20% damage from behind via `IsBehind(target, owner)` (`ShacoSpells.cs:204-226`). Minor: does not filter `damageSource`, so it also amplifies Ignite/item/proc damage from behind (Patch 4.20 applied to basic attacks and Two-Shiv Poison). Also hosts E's passive slow + non-champion miss chance while E is off cooldown (`ShacoSpells.cs:228-257`).
- [x] **Q — Deceive (`Deceive`):** 400-range blink, 3.5s stealth, next AA within 6s crits for `140/160/180/200/220%` (`ShacoSpells.cs:15-67, 260-313`). Note: `DeceiveCritBonus.OnHitUnit` consumes the buff on any attack (including turrets/wards) and `OnUpdateStats` adjusts crit dmg by `critMultiplier - 2.0f` (`ShacoSpells.cs:302`), which correctly modifies base 200% crit. Verify in-game that `hitResult = HitResult.HIT_Critical` inside `OnHitUnit` applies before damage resolution (vs needing `OnPreAttack`/`OnPreDealDamage`).
- [x] **W — Jack In The Box (`JackInTheBox`):** Spawns invisible-after-2s box (60s lifetime) that fears in 300 radius for `0.5/0.75/1/1.25/1.5s` and fires `35/50/65/80/95 + 0.2 AP` magic dmg every 0.55s for 5s (`ShacoSpells.cs:70-118, 315-424`). Minor: box shots are instant-hit (no missile) and do not call `BreakSpellShields`.
- [x] **E — Two-Shiv Poison (`TwoShivPoison`):** `50/90/130/170/210 + 1.0 bonus AD + 1.0 AP` magic damage + `10/15/20/25/30%` slow for 3s (`ShacoSpells.cs:121-156`). Minor: instant-hit instead of missile (`MissileSpeed=1500` in `.ini`), and `TwoShivPoisonSlow` uses additive `IncPercentMovementSpeedMod` instead of multiplicative (`ShacoSpells.cs:439`).
- [x] **R — Hallucinate (`HallucinateFull`):** 0.5s vanish, spawns 18s clone (75% dmg dealt, 150% dmg taken, matches real HP%), detonates for `300/450/600 + 1.0 AP` magic dmg (`ShacoSpells.cs:159-189, 457-626`). **Bug:** `HallucinateOwnerDR` (`ShacoSpells.cs:175, 510-544`) reads unused `HallucinateFull.ini` `E3=15` and grants Shaco a **phantom 15% damage reduction** while his clone is alive (not part of Patch 4.20 Hallucinate per `fontconfig_meta.json`). **Gap:** `Hallucinate` (`ExtraSpell1`, `ShacoSpells.cs:191-197`) is an empty stub — R recast cannot direct the clone. Unused field `originSpell` at `ShacoSpells.cs:461, 467`.
- **Extras / Cross-Cutting:** No mutable static state. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Remove phantom `HallucinateOwnerDR` 15% damage reduction (`ShacoSpells.cs:175, 510-544`) — verify against Patch 4.20 Shaco wiki/notes.
  - [x] Implement R recast / clone control in `Hallucinate` (`ShacoSpells.cs:191-197`) or verify engine handles alt-click pet control.
  - [x] Filter `Backstab.OnPreDealDamage` (`ShacoSpells.cs:212`) to basic attacks and E (`TwoShivPoison`), switch `TwoShivPoisonSlow` to `IncPercentMultiplicativeMovementSpeedMod` (`ShacoSpells.cs:439`), and verify `DeceiveCritBonus` crit timing in-game.

---

### [ ] Shen (`Shen`)

- **Files:** 1 file, ~548 lines (`Server/Content/Chronobreak-Scripts/Characters/Shen/ShenSpells.cs`)
- **Overview:** Very clean, self-contained Patch 4.20 Shen implementation (Ki Strike, Vorpal Blade, Feint, Shadow Dash, Stand United). All numbers match `.ini` data closely with only minor edge cases.
- **Status:** Solid baseline
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Ki Strike (`ShenWayOfTheNinjaMarker`):** 9s CD (matches `Shen.ini` `Passive1=9`; note `fontconfig_meta.json` tooltip says 8s), -1s per AA (-2s while Feint active), deals `4 + 4*lvl + 10% bonus HP` magic damage and restores `10/20/30` Energy at levels 1/7/13 (`ShenSpells.cs:229-317`). Clean, skips buildings.
- [x] **Q — Vorpal Blade (`ShenVorpalStar`):** `60/100/140/180/220 + 0.6 AP`, marks for 5s so allied champion damage heals attackers `6/10/14/18/22 + 1.5% Shen max HP` over 3s; killing target restores 33% instantly (`ShenSpells.cs:15-65, 320-390`). Minor: instant-hit instead of missile (`MissileSpeed=1500` in `.ini`).
- [x] **W — Feint (`ShenFeint`):** Shield `60/100/140/180/220 + 0.6 AP` for 3s, doubles Ki Strike CDR per AA (`ShenSpells.cs:68-90, 392-425`). Matches `ShenFeint.ini`.
- [x] **E — Shadow Dash (`ShenShadowDash`):** 600-range dash, `50/85/120/155/190 + 0.5 AP` magic damage, 1.5s taunt, 50% AA damage reduction, +40 Energy per champion hit (`ShenSpells.cs:93-139, 427-495`). Minor: `ShenShadowDashTauntDebuff.OnPreDealDamage` (`ShenSpells.cs:488-494`) reduces AA damage against all targets rather than only Shen.
- [x] **R — Stand United (`ShenStandUnited`):** 3s channel, `250/550/850 + 1.35 AP` shield for 5s (stays even if channel canceled, matching 4.20), teleports behind ally on completion (`ShenSpells.cs:142-215, 497-527`). Verified `CSpellScript.target` returns `_spell.GetTarget()` in `ChannelingStart()`.
- **Extras / Cross-Cutting:** `ShenKiAttack` (`ExtraSpell1`) defined as stub (`ShenSpells.cs:218-224`). No mutable static state. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [ ] Confirm whether Ki Strike CD should be `9s` (`Shen.ini`) or `8s` (`fontconfig_meta.json` tooltip) (`ShenSpells.cs:231`).
  - [ ] Scope `ShenShadowDashTauntDebuff` 50% AA reduction to damage dealt to Shen (`ShenSpells.cs:488-494`).
  - [ ] Test player channel cancel / interrupt of `ShenStandUnited` in-game (bot matches cannot verify).

---

### [ ] Shyvana (`Shyvana`)

- **Files:** 1 file, ~642 lines (`Server/Content/Chronobreak-Scripts/Characters/Shyvana/ShyvanaSpells.cs`)
- **Overview:** Full Patch 4.20 kit implemented including Human/Dragon form swapping, Fury system, Twin Bite cleave, Burnout trail, Flame Breath mark, and unstoppable Dragon's Descent leap. Main real bug is Q/W/E cooldowns resetting on form swap.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `0c891b8e`, `4f952f7d`.
  - Still open: CanCast is off for the whole leap, so W and summoner spells also wait for the landing (as in the converted Riot script).
  - Play-test: (1) Press R and spam E while flying: she must land at the full distance and deal damage; (2) Cast E in dragon form at Sivir with her shield up from far away: only the cone may use up the shield.
  - Check in the game client: R 0.25s wind-up animation and leap; Q/W/E HUD cooldown sweep after form swap; Burnout trail visuals.
  - Audit claims below that testing or code reading disproved: Dragon Twin Bite cleave does not need a building guard: its query flags already exclude turrets/buildings.
- [x] **Passive — Dragonborn (`ShyvanaPassive`):** +5/10/15/20 Armor & MR at levels 1/6/11/16, doubled in Dragon Form; +1/2/3 Fury per 1.5s and +2 Fury per AA (`ShyvanaSpells.cs:314-358, 577-640`).
- [x] **Q — Twin Bite (`ShyvanaDoubleAttack`, `ShyvanaDoubleAttackDragon`):** AA reset, second hit deals `80/85/90/95/100%` Total AD (+ Fury + E mark), Dragon Form cleaves cone, non-Q AAs reduce Q CD by 0.5s (`ShyvanaSpells.cs:93-120, 600-639`). Note: second hit uses raw `ApplyDamage` (cannot crit) and Q cleave does not guard against buildings (`IsBuilding` only checked in `ProcFlameBreathOnHit`).
- [x] **W — Burnout (`ShyvanaImmolationAura`, `ShyvanaImmolateDragon`):** `20/35/50/65/80 + 0.2 bonus AD` DPS, decaying `30/35/40/45/50%` MS, +1s per AA up to +4s, Dragon Form leaves burning trail (`ShyvanaSpells.cs:123-145, 383-442, 588-597`). Minor: `ShyvanaImmolationAura.OnUpdateActions` allocates 8 timers every 0.5s in Dragon Form with no cancellation if Shyvana dies/reverts mid-timer (checked `!shyv.Stats.IsDead` only).
- [x] **E — Flame Breath (`ShyvanaFireball`, `ShyvanaFireballDragon2`):** `60/100/140/180/220 + 0.6 AP` line / Dragon cone + 5s mark for 2% max HP magic on-hit (cap 100 vs non-champions) (`ShyvanaSpells.cs:148-252, 49-65`). Cosmetic: line 56 calls `GetMaxHealth(target, PrimaryAbilityResourceType.MANA)` (engine ignores `PARType`, harmless but misleading).
- [x] **R — Dragon's Descent (`ShyvanaTransformCast`, `ShyvanaTransform`):** 100 Fury requirement, unstoppable dash (`175/300/425 + 0.7 AP` + knockback), swaps form/spells via `PushCharacterData("ShyvanaDragon")` and `SetSpell`, drains 5 Fury/s (`ShyvanaSpells.cs:255-311, 452-558`). **Real Bug:** `ObjAIBase.SetSpell()` (`ObjAIBase.cs:772`) creates brand-new `Spell` instances on transform and revert (copying only `Level`, NOT remaining cooldown), so **entering or exiting Dragon Form resets Q, W, and E cooldowns to 0** (`ShyvanaSpells.cs:520-533`). Also `ShyvanaTransform.OnDeactivate` does not explicitly guard against being called after death/cleanup if `modelId == 0`.
- **Extras / Cross-Cutting:** All 5 `ExtraSpell` classes defined. `ShyvanaKit.States` static dict (`ShyvanaSpells.cs:30`) never resets on disconnect/new game. `PrimaryAbilityResourceType.Other` works in engine despite `Shyvana.ini` `PARType=Dragonfury`. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Preserve Q/W/E remaining cooldowns across `SetSpell` swaps in `ShyvanaTransform.OnActivate`/`OnDeactivate` (`ShyvanaSpells.cs:520-533`).
  - [ ] Guard `IsBuilding` in Dragon Twin Bite cleave (`ShyvanaSpells.cs:620-629`) and clear `ShyvanaKit.States` on activate/disconnect.
  - [ ] Clean up misleading `PrimaryAbilityResourceType.MANA` arg in `ProcFlameBreathOnHit` (`ShyvanaSpells.cs:56`) and verify `ShyvanaDragon` model swap & unstoppable leap in-game.

---

### [ ] Singed (`Singed`)

- **Files:** 1 file, ~550 lines (`Server/Content/Chronobreak-Scripts/Characters/Singed/SingedSpells.cs`)
- **Overview:** Patch 4.20 kit implemented including 4.19+ Goo-Fling root combo and 4.19+ Insanity Potion values (`35/50/80`). Notable bugs in premature Goo-Fling root timing, static `ActivePools` collision/cleanup, missing `CharScriptSinged` standard buffs, and missing `BreakSpellShields`.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 5).** Reviewed. Commits: `15ca3d08`.
  - Still open: W lands at once, although the spell data has a flying missile (speed 700).
  - Play-test: (1) Q: switch on and off, poison ticks steadily; (2) W then E: throwing someone into the glue roots them when they land.
- [x] **Passive — Empowered Bulwark (`EmpoweredBulwark`):** +25% max Mana as bonus Health (`SingedSpells.cs:186-201`). Matches Patch 4.20.
- [x] **Q — Poison Trail (`PoisonTrail`, `PoisonTrailCloud`, `PoisonTrailTarget`):** Toggle draining 13 mana/s, spawns invisible `TestCubeRender` clouds every 0.5s / 60 units (3.25s duration, 180 radius), applies `22/34/46/58/70 + 0.3 AP` DPS over 2s (`SingedSpells.cs:15-44, 204-371`). Matches `PoisonTrail.ini`. Note: spawns up to ~7+ hidden minions simultaneously per Singed.
- [x] **W — Mega Adhesive (`MegaAdhesive`, `MegaAdhesiveZone`):** 265-radius pool lasting 5s slowing `35/45/55/65/75%` (`SingedSpells.cs:47-85, 374-482`). **Bug:** `ActivePools` is a `static readonly List` with no game-start reset, and `OnDeactivate` deletes by `CasterNetId && Vector3.DistanceSquared(p.Pos, zonePos) < 1f` (`SingedSpells.cs:458`), which can delete a newer pool cast on the same spot.
- [x] **E — Fling (`Fling`):** Throws target 550 units behind Singed, deals `80/125/170/215/260 + 0.75 AP` magic dmg (`SingedSpells.cs:88-150`). **Bug:** Checks `MegaAdhesiveZone.IsInsideSingedAdhesive(owner.NetId, landPos)` **immediately at cast time** (`SingedSpells.cs:140-149`) and roots the target mid-air before landing (also wrong if the throw is cut short by a wall or the pool expires mid-flight). Missing `BreakSpellShields(target)`.
- [x] **R — Insanity Potion (`InsanityPotion`):** +`35/50/80` AP, Armor, MR, MS, HP5, MP5 for 25s (`SingedSpells.cs:153-179, 485-538`). Matches Patch 4.19/4.20!
- **Extras / Cross-Cutting:** `CharScriptSinged.OnActivate()` (`SingedSpells.cs:544-548`) omits `ChampionChampionDelta` and `APBonusDamageToTowers` (unlike all other champs in this batch). No `ExtraSpell`s in `Singed.ini`. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Fix `GetGameTime()` (seconds) mixed with `ExecutePeriodically()` (milliseconds) at `SingedSpells.cs:232, 307, 365, 435` — causes immediate double-ticks (`Functions.CS.cs:19-34`).
  - [x] Delay Goo-Fling root check until target lands instead of cast time (`SingedSpells.cs:140-149`), and add `BreakSpellShields(target)` on E.
  - [x] Key `MegaAdhesiveZone.ActivePools` by zone entity `NetId` (not position) and clear on game start/disconnect (`SingedSpells.cs:376, 458`).
  - [x] Add `ChampionChampionDelta` and `APBonusDamageToTowers` in `CharScriptSinged.OnActivate()` (`SingedSpells.cs:544`).

---

### [ ] Sion (`Sion`)

- **Files:** 1 file, ~878 lines (`Server/Content/Chronobreak-Scripts/Characters/Sion/SionSpells.cs`)
- **Overview:** Patch 4.20 (4.18 VGU) kit implemented cleanly with Glory in Death zombie form, Q charge cone, W max-HP stacking/shield/recast detonation, E shout+kick, and R unstoppable charge. Main real bug is human players staying stuck channeling Sion R for up to 8s after crash/recast.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `ebd8fd8e`, `0d1ddfc3`.
  - Play-test: (1) Charge R across a lane; pressing Q must not stop it; (2) Hold Q fully and release on an enemy; (3) Die and fight on as the zombie, then respawn normally.
  - Check in the game client: R: client channel bar and dash after the server ends the channel; R and Q recast on key press/release; Zombie form as a player: controls, HUD, death after it ends.
  - Audit claims below that testing or code reading disproved: R problem is not the bot-only StopChanneling: the charge only started after the 8 s channel completed, for everyone.
- [x] **Passive — Glory in Death (`SionPassive`, `SionPassiveZombie`):** Sets `becomeZombie = true` on death, +100% lifesteal/+100% AS, 10% target max HP on-hit (cap 75 vs neutral), ramping true-damage drain, Death Surge +50% MS on Q/W/E/R press (`SionSpells.cs:402-559`). Matches Patch 4.20.
- [x] **Q — Decimating Smash (`SionQ`):** Up to 2s channel in 750×300 cone; `<1s` slows 50%, `>=1s` knocks up and stuns `1.25–2.25s`; scales `20/40/60/80/100 + 0.6 AD` to `60/120/180/240/300 + 1.8 AD`, 60% vs non-champions (`SionSpells.cs:28-156`). Minor: Patch 4.20 deals 80% to monsters (only 60% to minions), and `SionQ.OnMoveEnd` bounce is tiny (10f speed/10f dist).
- [x] **W — Soul Furnace (`SionW`, `SionWShield`):** Passive grants +2/+10 permanent HP on kill/assist (`SionSpells.cs:429-455`) — approximation `target.Stats.HealthPoints.Total >= 750f` misclassifies early cannon/large monsters (<750 HP) and late small monsters (>750 HP). Active shield `30/55/80/105/130 + 0.4 AP + 10% max HP`, detonates after 2s recast or 6s expiry for `40/65/90/115/140 + 0.4 AP + 10/11/12/13/14%` target max HP (cap 400 vs non-champions) (`SionSpells.cs:159-201, 561-664`).
- [x] **E — Roar of the Slayer (`SionE`):** `70/105/140/175/210 + 0.4 AP`, `40/45/50/55/60%` slow + 20% armor shred for 2.5s; kicks first non-champion 1300 units dealing +50% damage along line (`SionSpells.cs:204-312`). Minor: kicked-line damage applies immediately on first-hit impact rather than as the kicked minion travels.
- [x] **R — Unstoppable Onslaught (`SionR`, `SionRCharge`):** Unstoppable charge scaling `150/300/450 + 0.4 bonus AD` to `300/600/900 + 0.8 bonus AD` and `0.75–1.75s` stun over 2500 distance, recastable (`SionSpells.cs:315-380, 699-852`). **Real Bug:** `SionR.ini` sets `ChannelDuration=8`, and `SionRCharge.OnDeactivate()` only calls `StopChanneling` inside `if (sion.IsBot)` (`SionSpells.cs:807-811`), leaving **human players stuck channeling for up to 8s** after colliding or recasting!
- **Extras / Cross-Cutting:** All 12 `ExtraSpell` classes defined as stubs. Static dictionaries (`BonusHpMap`, `Active`) reset/clean up in `OnActivate`/`OnDeactivate`. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [ ] Call `StopChanneling` unconditionally in `SionRCharge.OnDeactivate()` (`SionSpells.cs:807-811`), not just for `sion.IsBot`, and verify human player steering/canceling of Sion R in-game.
  - [x] Replace `HealthPoints.Total >= 750f` heuristic (`SionSpells.cs:435`) with real large minion/monster classification.
  - [x] Differentiate 80% monster vs 60% minion damage on `SionQ` (`SionSpells.cs:135`) and add travel delay for `SionE` kicked-minion pass-through hits (`SionSpells.cs:288-308`).

---

### [ ] Sivir (`Sivir`)

- **Files:** 5 files, ~657 lines (`Server/Content/Chronobreak-Scripts/Characters/Sivir/`: `CharScriptSivir.cs`, `SivirQ.cs`, `SivirW.cs`, `SivirE.cs`, `SivirR.cs`)
- **Overview:** Thoroughly reworked Patch 4.20 Sivir with correct `.ini`-driven numbers. **Verification of caller notes:** `SivirRMissile` class really is missing (listed as `ExtraSpell6` in `Sivir.ini`), **however** `SivirRMissile.ini` is unused leftover template data (`CD=4, R=10000, E1=80..260`) not used by 4.20 On The Hunt. All **5 flagged `.troy` names** (`OntheHuntBase_buf.troy`, `OntheHunt_buf.troy`, `SivirRicochetBuff.troy`, `Sivir_PassiveHaste.troy`, `SpiralBlade_tar.troy`) are **false alarms** — they appear only inside `// Was "..."` comments; live code already uses valid `ContentCache.json` names (`Sivir_Base_R_Boost.troy`, `Sivir_Base_R_Allyboost.troy`, `Sivir_Base_W_Buff.troy`, `Sivir_Base_passivehaste.troy`, `Sivir_Base_Q_tar.troy` [case-insensitive match]). Found a real bug in R's ally MS decay!
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `8d1221ab`, `f48642f7`.
  - Play-test: (1) W: the next three attacks bounce to other enemies, never to allies; (2) E blocks one spell and gives mana back, but does not block attacks; (3) Start an attack with W and cancel it: you still get three bouncing attacks.
  - Check in the game client: Ricochet stack counter and three empowered attacks; Boomerang return leaving without a cast animation.
  - Audit claims below that testing or code reading disproved: Q: SivirQMissileReturnDead is not needed, the normal return still flies after death.
- [x] **Passive — Fleet of Foot (`SivirPassive`, `SivirPassiveSpeed`):** +30/35/40/50 flat MS (levels 1/6/11/16) for 2s on attacking or damaging enemy champions (`CharScriptSivir.cs:54-137`). Matches `Sivir.ini`.
- [x] **Q — Boomerang Blade (`SivirQ`, `SivirQMissile`, `SivirQMissileReturn`):** Out-and-back boomerang reading `SivirQ.ini` (`25/45/65/85/105 + 0.7/0.8/0.9/1.0/1.1 Total AD + 0.5 AP`, 15% falloff, 40% floor) (`SivirQ.cs:19-165`). Minor bugs: `SivirQMissile.OnMissileEnd` always casts `SivirQMissileReturn` (slot 3) even when dead (`SivirQMissileReturnDead` slot 4 is never cast); `charVars.PercentOfAttack` is shared across overlapping Q casts; missing `BreakSpellShields`.
- [x] **W — Ricochet (`SivirW`, `SivirWAttack`, `SivirWAttackBounce`):** 3 empowered attacks (6s window) bouncing `50/55/60/65/70%` Total AD up to 6 hits; CD starts after buff ends (`SivirW.cs:16-158`). Minor: primary and bounce hits use raw `ApplyDamage` so neither can crit (4.20 allowed Ricochet crits).
- [x] **E — Spell Shield (`SivirE`, `SpellShield`):** 1.5s shield refunding `80/95/110/125/140` mana (`SivirE.cs:16-102`). **Bug:** `willRemove = true` is set in `OnAllowAdd`/`OnBeingSpellHit`, while removal + mana refund wait until `OnUpdateStats()` (`SivirE.cs:58, 65-75, 98`); until then `OnPreDamage` zeroes **all** incoming damage (can block multiple hits in the same tick).
- [x] **R — On The Hunt (`SivirR`, `OnTheHunt`, `OnTheHuntAuraBuff`, `SivirOnTheHuntPassive`):** Passive `+40/60/80%` AS during Ricochet; active 8s MS burst `60% -> 20%` after `2/4/6s` (`SivirR.cs:17-171`). **Real Bug:** `OnTheHunt.RefreshAllies()` re-applies `OnTheHuntAuraBuff` every 1s with `BuffAddType.RENEW_EXISTING` (`SivirR.cs:105-106`), which calls `ResetTimeElapsed()` in `BuffManager.Slot.Renew()`. Because `OnTheHuntAuraBuff.OnUpdateStats()` checks `lifeTime < decayTime` (`SivirR.cs:143`), **allies reset `lifeTime` to 0 every second and never decay from 60% MS to 20% MS**! (Also late-joining allies get full `decayTime` of 60% MS instead of matching Sivir's remaining phase.)
- **Extras / Cross-Cutting:** `SivirRMissile` (`ExtraSpell6` in `Sivir.ini`) is missing a class (unused template `.ini`). `Sivir_Base_Q_tar.troy` differs only in casing from `ContentCache.json`; all other `.troy` names are exact matches. No mutable static state.
- **Pending To-Do:**
  - [x] Fix `OnTheHuntAuraBuff` MS decay (`SivirR.cs:105-106, 143`): pass Sivir's current phase/remaining burst time (or absolute `burstEndTime`) instead of relying on ally `lifeTime` reset by `RENEW_EXISTING`.
  - [x] Fix `SpellShield` (`SivirE.cs:58-84`) to avoid absorbing unrelated hits between `willRemove = true` and `OnUpdateStats()`.
  - [ ] Track Q boomerang falloff per cast instead of shared `charVars.PercentOfAttack` (`SivirQ.cs:50, 83`), call `BreakSpellShields` on Q, and optionally add a stub `SivirRMissile` only if `ExtraSpell` parity checks require it.

---

### [ ] Skarner (`Skarner`)

- **Files:** 1 file, ~547 lines (`Server/Content/Chronobreak-Scripts/Characters/Skarner/SkarnerSpells.cs`)
- **Overview:** Patch 4.20 (4.10 rework) kit implemented across Crystallizing Sting passive, Crystal Slash, Crystalline Exoskeleton, Fracture, and Impale. Has one **severe stat-multiplication bug** on Q stacks and missing spell-shield breaks on E/R.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `196abf96`, `1e1e6516`.
  - Play-test: (1) Q an enemy a few times, then attack: the sting stuns; (2) R an enemy and drag them; (3) R an enemy with a spell shield: you can still attack.
  - Check in the game client: Crystal Venom stack marks; R drag.
- [x] **Passive — Crystallizing Sting (`SkarnerPassive`, `SkarnerPassiveBuff`):** 3 stacks trigger `15 + 5*lvl` magic damage + `0.5/0.75/1.0s` stun (levels 1/6/11) + 6s immunity (`SkarnerSpells.cs:21-60, 275-329`). Minor: `SkarnerPassiveBuff.UpdateStackParticle()` spawns a new particle emitter on stack changes without removing the previous stack emitter (`SkarnerSpells.cs:301-312`).
- [x] **Q — Crystal Slash (`SkarnerVirulentSlash`):** `18/28/38/48/58 + 0.4 bonus AD` physical (+ equal magic + 0.2 AP when charged), -0.5s CD per AA (-1.0s vs champs) (`SkarnerSpells.cs:63-112, 331-356, 527-534`). **Severe Bug:** `SkarnerVirulentSlash` buff uses `BuffAddType.STACKS_AND_RENEWS` (max 3) AND multiplies `asPerStack * stacks` and `msPerStack * stacks` inside `OnUpdateStats()` (`SkarnerSpells.cs:109, 351-353`). Because `BuffManager.UpdateStats()` runs on **every stack**, 2 stacks grant **4×** and 3 stacks grant **9×** the intended bonus (**+144% AS and +54% MS** at rank 5 instead of +48% AS / +18% MS!).
- [x] **W — Crystalline Exoskeleton (`SkarnerExoskeleton`):** Shield `80/135/190/245/300 + 0.8 AP` (6s) and ramping MS `16/20/24/28/32%` over 3s (`SkarnerSpells.cs:115-135, 358-401`). Matches `SkarnerExoskeleton.ini`.
- [x] **E — Fracture (`SkarnerFracture`, `SkarnerFractureMissile`):** Piercing line missile (`ExtraSpell1`) dealing `40/60/80/100/120 + 0.4 AP`, `45/50/55/60/65%` slow (2.5s), + Venom stack (`SkarnerSpells.cs:138-193`). Missing `BreakSpellShields`.
- [x] **R — Impale (`SkarnerImpale`):** 1.75s suppression drag, `100/150/200 + 0.5 AP` on start and end, consumes Venom stacks for `50/75/100` magic dmg per stack (`SkarnerSpells.cs:196-237, 421-489`). Missing `BreakSpellShields`! Note: dragging uses `TeleportToPosition` every tick when distance > 175f.
- **Extras / Cross-Cutting:** All 4 `ExtraSpell` classes defined. No mutable static state. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [x] Fix **9× Q stack bug** in `SkarnerVirulentSlash.OnUpdateStats()` (`SkarnerSpells.cs:351-353`): apply `asPerStack` and `msPerStack` once per stack (do not multiply by `stacks`).
  - [x] Add `BreakSpellShields` to `SkarnerFractureMissile` (`SkarnerSpells.cs:178`) and `SkarnerImpale` (`SkarnerSpells.cs:204`).
  - [x] Remove prior stack particle emitter when updating Crystal Venom stacks (`SkarnerSpells.cs:301-312`).

---

### [ ] Sona (`Sona`)

- **Files:** 1 file, ~704 lines (`Server/Content/Chronobreak-Scripts/Characters/Sona/SonaSpells.cs`)
- **Overview:** Patch 4.20 (4.13 aura-zone rework) kit implemented with Power Chord, Q/W/E aura zones, and Crescendo passive aura scaling. Two clear Patch 4.20 mismatches: Q Power Chord bonus is 40% instead of 50%, and Q/W/E auras never extend duration when tagging allies.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Power Chord (`SonaPassive`, `SonaPowerChordReady`):** Every 3 spells empowers next AA with `13–192 + 0.2 AP` magic dmg + song effect (`SonaSpells.cs:267-412`). **Bug:** Staccato (Q) multiplies by `1.40f` (+40%) instead of `1.50f` (+50%, `SonaQ.ini` `E6=50` and `fontconfig_meta.json`) (`SonaSpells.cs:362`). Diminuendo (W, `20% + 2% per 100 AP` for 3s) and Tempo (E, `40% + 4% per 100 AP` for 2s) match `.ini`. Minor: `SonaETempo` uses additive `IncPercentMovementSpeedMod` (`SonaSpells.cs:453`).
- [ ] **Q — Hymn of Valor (`SonaQ`, `SonaQAura`):** 2 nearest bolts (`40/80/120/160/200 + 0.5 AP`), aura next-AA bonus (`20/30/40/50/60 + R + 0.2 AP`) (`SonaSpells.cs:22-86, 456-521`). **Gap:** missing `+0.5s` aura duration extension per ally tagged (`SonaQ.ini` `E5=0.5`).
- [ ] **W — Aria of Perseverance (`SonaW`, `SonaWAura`):** Heals self + lowest-HP% ally (`30/50/70/90/110 + 0.2 AP`, +0.5% per 1% missing HP), shield aura (`35/55/75/95/115 + R + 0.2 AP`) (`SonaSpells.cs:89-151, 524-598`). **Gap:** missing `+0.5s` aura duration extension per ally tagged (`SonaW.ini` `E8=0.5`).
- [ ] **E — Song of Celerity (`SonaE`, `SonaEAura`):** Self decaying MS (`13/14/15/16/17% + R + 7.5% per 100 AP`), ally MS (`10/11/12/13/14% + R + 3.75% per 100 AP`, 1.5s) (`SonaSpells.cs:154-192, 600-677`). **Gap:** missing `+0.5s` aura and self-MS extension per ally tagged (`SonaE.ini` `E6=0.5`).
- [x] **R — Crescendo (`SonaR`):** 1000×280 line stun (`150/250/350 + 0.5 AP`, 1.5s) + passive aura bonuses (`+10/20/40` Q, `+10/20/40` W, `+2/4/6%` E) (`SonaSpells.cs:195-253`). Minor: uses `ApplyStun` (no dance animation).
- **Extras / Cross-Cutting:** Static `States`/`Instances` dicts (`SonaSpells.cs:278, 292`) reset/remove cleanly in `OnActivate`/`OnDeactivate`. Q/W/E bolts/heals are instant-hit (no missiles). All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [ ] Change Sona Q Power Chord Staccato multiplier from `1.40f` to `1.50f` (`SonaSpells.cs:362`).
  - [ ] Implement `+0.5s` aura duration extension (and self-MS extension on E) when tagging allies (`SonaSpells.cs:456-635`).
  - [ ] Switch `SonaETempo` to `IncPercentMultiplicativeMovementSpeedMod` (`SonaSpells.cs:453`).

---

### [ ] Soraka (`Soraka`)

- **Files:** 1 file, ~396 lines (`Server/Content/Chronobreak-Scripts/Characters/Soraka/SorakaSpells.cs`)
- **Overview:** Patch 4.20 (4.17 rework) kit implemented cleanly (Salvation, Starcall + W passive heal, Astral Infusion HP cost, Equinox silence/root zone, Wish global heal + GW cleanse). Mostly minor gaps (fake missile visual, E `maxStack: 1`, silence spam, hardcoded GW list).
- **Status:** Solid baseline
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Salvation (`SorakaPassive`):** +70% MS when facing (`dot >= 0.35f`) an allied champion below 40% HP within 2500 range (`SorakaSpells.cs:253-299`). Uses `soraka.Direction` rather than movement direction.
- [ ] **Q — Starcall (`SorakaQ`):** `70/110/150/190/230 + 0.35 AP` outer, 150% + `30/35/40/45/50%` slow in center (2s); W passive heals `25/35/45/55/65 (+0.4 AP)` to `50/70/90/110/130 (+0.8 AP)` per champion hit based on missing HP (`SorakaSpells.cs:20-118`). Minor: uses `CreateTimer` + one-shot `Soraka_Base_Q_Mis.troy` instead of a real missile (`SorakaSpells.cs:63-68`).
- [ ] **W — Astral Infusion (`SorakaW`):** `120/150/180/210/240 + 0.6 AP` heal, costs 10% max HP (clamped above 1 HP), blocked below 5% HP (`SorakaSpells.cs:121-155`). `IncHealth(owner, -safeCost, owner)` verified safe in `AttackableUnit.TakeHeal`. Minor: `CanCast()` doesn't prevent casting on self (`TargetExecute` returns early).
- [ ] **E — Equinox (`SorakaE`, `SorakaEZone`):** `70/110/150/190/230 + 0.4 AP` on cast and expiry, silence zone for 1.5s, root `1/1.25/1.5/1.75/2s` on expiry (`SorakaSpells.cs:158-204, 321-380`). Minor bugs: `SorakaEZone` uses `BuffAddType.STACKS_AND_OVERLAPS` with `maxStack: 1` (`SorakaSpells.cs:202`); `ApplySilence(..., 0.35f)` spams every tick (`SorakaSpells.cs:357`); expiry damage/root omits `BreakSpellShields`.
- [ ] **R — Wish (`SorakaR`):** Global `150/250/350 + 0.55 AP` heal (+50% below 40% HP), cleanses 9 hardcoded Grievous Wounds buff names (`SorakaSpells.cs:207-244`). **Unverified:** whether those 9 strings match the exact Chronobreak buff names for Grievous Wounds sources.
- **Extras / Cross-Cutting:** All 4 `ExtraSpell` classes defined as stubs. No mutable static state. All `.troy` literals valid in `ContentCache.json`.
- **Pending To-Do:**
  - [ ] Increase `maxStack` on `SorakaEZone` (`SorakaSpells.cs:202`), add `BreakSpellShields` on E expiry (`SorakaSpells.cs:368`), and replace per-tick `ApplySilence(..., 0.35f)` if possible.
  - [ ] Verify the 9 hardcoded `GrievousBuffs` names (`SorakaSpells.cs:209-213`) against actual Chronobreak script buff names.

---

### [ ] Swain (`Swain`)

- **Files:** 1 file, ~603 lines (`Server/Content/Chronobreak-Scripts/Characters/Swain/SwainSpells.cs`)
- **Overview:** Patch 4.20 kit implemented (Carrion Renewal, Beatrice Decrepify, Nevermove, Torment, Ravenous Flock). Works functionally via missiles and model swaps, but has a fragile static FIFO heal queue on R, zero `SpellEffectCreate` visuals across the entire file, Torment excluding periodic damage from its amp, and a 1s delay in R's mana ramp.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `10803685`, `81066c64`.
  - Still open: W does nothing if Swain dies before it lands (as before).
  - Play-test: (1) W: warning ring, then root; (2) R on and off: bird form, heals, mana cost climbs; (3) Q on an enemy: the bird slows and hits 3 times.
  - Check in the game client: Beatrice model still renders with the new server SwainBeam.ini; W warning ring and burst, E marker, R transform particles.
  - Audit claims below that testing or code reading disproved: R heal FIFO cannot reorder: a self-targeted heal missile resolves instantly; Q needs no BreakSpellShields: engine handles targeted spells.
- [x] **Passive — Carrion Renewal (`CharScriptSwain`):** Restores `9 + level` mana on non-champion kill and `9%` max mana on champion kill/assist (`SwainSpells.cs:553-582`). Matches Patch 4.20.
- [x] **Q — Decrepify (`SwainDecrepify`):** Spawns Beatrice minion (`SwainBeam`) ticking `25/40/55/70/85 + 0.3 AP` ×3 over 3s and slowing `20/25/30/35/40%` (`SwainSpells.cs:11-37, 206-378`). Missing `BreakSpellShields`.
- [x] **W — Nevermove (`SwainShadowGrasp`):** `80/120/160/200/240 + 0.7 AP` + 2s root after 0.875s delay (`SwainSpells.cs:40-73`). **Bugs:** zero warning/talon/impact particles (`SpellEffectCreate` is not called anywhere in `SwainSpells.cs`), missing `BreakSpellShields`, and no `IsDead` check on `unit` inside the timer loop (`SwainSpells.cs:62-68`).
- [x] **E — Torment (`SwainTorment`):** `75/115/155/195/235 + 0.8 AP` over 4s + `8/11/14/17/20%` damage amp (`SwainSpells.cs:76-95, 420-470`). **Bug:** `OnTakeDamage` excludes all `DAMAGE_SOURCE_PERIODIC` (`SwainSpells.cs:452`), which skips Torment's own ticks (Wait: real 4.20 Torment amplified all Swain damage including DoTs/Ignite!) and could accidentally exclude Ignite/Liandry's.
  - **CRITICAL (verified):** `OnTakeDamage` (`SwainSpells.cs:449`) fires *after* HP subtraction (`AttackableUnit.cs:797-799`), so the entire `damageAmount *= amp` amplification is a **dead no-op**.
- [x] **R — Ravenous Flock (`SwainMetamorphism`, `SwainMetaHealTracker`, `SwainMetaNuke`, `SwainMetaHeal`):** raven form (`SwainRaven`), up to 3 ravens/s for `50/70/90 + 0.2 AP`, heals 75% vs champions / 25% vs minions, cost `25 + 5/6/7 per sec` (`SwainSpells.cs:98-174, 472-540`). **Bug 1:** `SwainKit.Heals` static `Dictionary<uint, Queue<float>>` (`SwainSpells.cs:181`) never clears between games/disconnects and corrupts champion vs minion heal amounts if missiles arrive out of order or fail to land. **Bug 2:** `OnActivate()` fires wave 1 immediately (`SwainSpells.cs:501`) and `OnUpdateActions()` charges `cost = 25` again at t=1s before incrementing `cost += increase` (`SwainSpells.cs:515-517`), delaying the mana-cost ramp by 1s.
- **Extras / Cross-Cutting:** All 3 `ExtraSpell` classes defined. Zero `SpellEffectCreate` calls anywhere in the file (W warning ring, E visuals, R cast/aura effects missing). Static `SwainKit.Heals` leaks across games.
- **Pending To-Do:**
  - [x] **CRITICAL (verified in `AttackableUnit.cs:797-799`):** Move `SwainTorment` damage amplification (`SwainSpells.cs:449`) from `OnTakeDamage` (fires *after* HP is subtracted — currently a **dead no-op**) to `OnPreDamage`/`OnPreMitigationDamage`.
  - [x] Replace `SwainKit.Heals` static FIFO queue (`SwainSpells.cs:181-201`) with per-missile heal tracking (or immediate heal with visual missile) and clear on disconnect/reset.
  - [x] Fix `SwainMetaHealTracker` initial mana-cost ramp (`SwainSpells.cs:495-517`) so t=1s charges `25 + increase`, not `25` a second time.
  - [x] Add `SpellEffectCreate` visuals for W/E/R (especially Nevermove's warning ring), `IsDead` check in `SwainShadowGrasp` timer (`SwainSpells.cs:62`), and `BreakSpellShields` on Q/W/E.
  - [x] Verify whether `SwainTorment.OnTakeDamage` (`SwainSpells.cs:452`) should amplify `DAMAGE_SOURCE_PERIODIC` (Ignite / DoTs / Torment).

---

### [ ] Syndra (`Syndra`)

- **Files:** 7 files, 1186 lines (`Server/Content/Chronobreak-Scripts/Characters/Syndra/`)
- **Overview:** Core Q/W/E/R mechanics and Transcendent max-rank upgrades are implemented, including sphere tracking and E-sphere stuns. However, orbiting passive spheres are completely stubbed out, `CharScriptSyndra` mutates shared cached `SpellData`, W has grab-filter/stuck-slot/instant-release bugs, and R fires timers instead of missiles.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `4beea8ad`, `e5ed9d40`.
  - Still open: Damage to the thrown unit is from memory of 4.20, not from a source; R missiles land slightly before the leftover spheres appear.
  - Play-test: (1) Q then E to stun with a sphere; (2) W a minion and throw it at an enemy; (3) R with several spheres out.
  - Check in the game client: R sphere missiles (SyndraRSpell.ini MissileSpeed 1 -> 1100); W held/thrown unit; R range circle at rank 3 (display override removed).
- [x] **Passive — Transcendent (`SyndraPassive`):** E rank-5 swaps to `SyndraE5` (`CharScriptSyndra.cs:28-36`), Q rank-5 adds +15% vs champions (`SyndraQ.cs:90`), W rank-5 extends slow 1.5s -> 2.0s (`SyndraW.cs:199`). **Bug:** R rank-3 mutates the **shared static `SpellData` cache** (`owner.Spells.R.Data.CastRange[3] = 750f; owner.Spells.R.Data.CastRangeDisplayOverride = 750f;` at `CharScriptSyndra.cs:45-46`), leaking 750 range to all Syndra instances and later games.
- [x] **Q — Dark Sphere (`SyndraQ`):** 0.6s delayed AoE + 6s sphere spawn. Reads `Effect1Amount`/`Effect2Amount` with 4.20 fallbacks (70/110/150/190/230 + 0.6 AP). Clean baseline; `ExplosionRadius` is 200f (`SyndraQ.ini` `CastRadius=180`).
- [x] **W — Force of Will (`SyndraW` / `SyndraWCast`):**
  - **Bug (`SyndraW.cs:74`, `SyndraPackage.cs:26`):** `GrabbableUnits` includes `AffectNeutral` and only excludes `Champion | BaseTurret | ObjBuilding` — does not exclude epic monsters (Dragon/Baron/Vilemaw) or wards/traps.
  - **Bug (`SyndraW.cs:281-285`):** `SyndraWHeld.OnUpdateActions` returns silently if the held unit or Syndra dies without calling `ClearHeld(syndra)`, leaving W stuck on `SyndraWCast` until recast or 5s expiry.
  - **Bug (`SyndraW.cs:169-203`):** `SyndraWCast` immediately removes `SyndraWHeld` on cast (restoring movement/targeting/invulnerability before `travelTime` 0.20–0.45s finishes) and teleports after a timer with no projectile/arc. Timer does not check `IsDead(syndra)`.
  - **Bug (`SyndraW.cs:273-312`):** Non-buff-scoped `SetCanMove`/`SetCanAttack`/`SetCanCast`/`SetTargetable`/`SetInvulnerable` clobber other buffs on deactivate.
  - Hardcodes damage/slow (`40 + 40*rank`, `20 + 5*rank`) and cooldown (`13 - r` in `SyndraPackage.cs:156`) instead of reading `Effect` arrays (`SyndraW.ini` `Effect1..4`, `SyndraWCast.ini` `Cooldown1..5`).
- [x] **E — Scatter the Weak (`SyndraE` / `SyndraE5`):** Uses correct Extra slot indices (`Extra[1]` = `SyndraEMissile`, `Extra[5]` = `SyndraE5Missile` matching `Syndra.ini`). **Issues:** no null-check on `caster.Spells.Extra[extraIdx]` (`SyndraE.cs:46-47`); hardcodes damage (`25 + 45*rank` + 0.4 AP at `SyndraE.cs:65`) instead of reading `Effect1Amount`/`Coefficient`; `hitDelay` timer checks `IsDead(victim)` but not `IsDead(syndra)`.
- [x] **R — Unleashed Power (`SyndraR`):** Consumes up to 4 ground spheres immediately (`SyndraR.cs:37-43`) + 3 orbiting spheres (max 7). **Issues:** no missiles are spawned (only `Syndra_Base_R_sphereActivate.troy` + timers); `impactDelay` timer doesn't check `IsDead(syndra)` and still spawns landing spheres around `victim.Position` even if `victim` died (`SyndraR.cs:67-84`).
- **Extras / Cross-Cutting:**
  - **`SyndraFollower.cs`:** `CreateOrb()` is commented out and returns `null` (3 orbiting spheres never render); `OnActivate()` and `OnResurrect()` dereference `FollowerObject` without null-check; `RemoveOrbs()` passes `null` to `RemoveParticle`. Contains `//TODO`, `//HACK` (lines 17-18), and `/// ISSUE:` (line 54) comments.
  - **`SyndraPackage.cs:29-30`:** Static `ConcurrentDictionary<uint, ...>` (`ActiveSpheres`, `WStates`) are never purged on disconnect/match end.
- **Pending To-Do:**
  - [x] Fix shared `SpellData` mutation in `CharScriptSyndra.cs:45-46` (per-unit range override instead of mutating cached `CastRange[3]` / `CastRangeDisplayOverride`).
  - [x] Exclude epic monsters/wards/traps in `SyndraW.cs:74` (`GrabbableUnits`).
  - [x] Call `ClearHeld(syndra)` when held unit or Syndra dies in `SyndraW.cs:281-285`.
  - [x] Fix `SyndraWCast` premature `SyndraWHeld` removal (`SyndraW.cs:169`) and switch status flags to buff-scoped `Buff.SetStatusEffect` (`SyndraW.cs:273-312`).
  - [ ] Null-check `FollowerObject` and restore orbiting sphere visuals (or clean up stub) in `SyndraFollower.cs:17-97`.
  - [x] Add `IsDead(syndra)` checks and stop spawning spheres for dead targets in `SyndraE.cs` / `SyndraR.cs:67-84`.
  - [ ] Read `Effect` arrays in `SyndraW.cs:196`, `SyndraE.cs:65`, `SyndraPackage.cs:156` and clear `SyndraPackage` dicts on match end/disconnect.

---

### [ ] Talon (`Talon`)

- **Files:** 1 file, 664 lines (`Server/Content/Chronobreak-Scripts/Characters/Talon/TalonSpells.cs`)
- **Overview:** Full 4.20 kit implemented (post-4.17 Cutthroat 99% slow rework, Noxian Diplomacy bleed+vision, Rake out/back, Shadow Assault ring+stealth+converge). Main concrete math bug is **Rake W scaling at 0.3 bonus AD per pass instead of 0.6**.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `742dc8e1`, `1e487814`.
  - Still open: R's cooldown starts when stealth ends, not at the cast; The returning blades of W and R are a second hit that a used-up shield does not block.
  - Play-test: (1) W: blades hit going out and coming back; (2) E then attack: more damage for 3s; (3) R: invisible, blades return when you attack or press R again.
  - Check in the game client: R stealth, W/R blade visuals; W cast animation.
  - Audit claims below that testing or code reading disproved: Q bleed ticks match Effect5=6 at every rank, no live bug; Talon static dictionaries cause no wrong behaviour (keyed per caster, cleared per cast).
- [x] **Passive — Mercy (`CharScriptTalon.OnPreDealDamage`):** +10% AA damage vs `SLOW | STUN | SNARE | SUPPRESSION` (`TalonSpells.cs:650`). Matches 4.20 tooltip.
- [x] **Q — Noxian Diplomacy (`TalonNoxianDiplomacy` / `TalonNoxianDiplomacyAttack`):** AA override + bonus hit (`Effect2 + 0.3 bonus AD`) + champion bleed (`Effect1 + 1.0 bonus AD`) + 400u perception bubble. Minor: `TalonBleedBuff` hardcodes `ticks >= 6` (`TalonSpells.cs:430,440`) and `6f` bubble duration even if `Effect5Amount` differs; `OnDeactivate` uses `Effect4Amount[rank]` (matches `Cooldown1..5`: 8/7/6/5/4).
- [x] **W — Rake (`TalonRake` / `TalonRakeMissileOne` / `TalonRakeMissileTwo`):** **MAJOR BUG (`TalonSpells.cs:298`):** `TalonKit.RakeHit` uses `bonusAd * 0.3f` per pass (0.6 total bonus AD), half of Patch 4.20's **0.6 bonus AD per pass (1.2 total)** (`TalonRakeMissileTwo.ini` has `Coefficient=0.6`). Extra slot indices (`Extra[1]`, `Extra[2]`) match `Talon.ini`. No explicit building/ward exclusion in `RakeHit`.
- [x] **E — Cutthroat (`TalonCutthroat`):** Blinks behind target (fallback to front if unpathable), applies 99% slow for 0.25s + 3/6/9/12/15% damage amp for 3s (`TalonSpells.cs:157-159`). Matches Patch 4.20.
  - **CRITICAL (verified):** `TalonSpells.cs:466` mutates `damageAmount *= multiplier` inside `OnTakeDamage`, which fires *after* HP subtraction (`AttackableUnit.cs:797-799`) — the entire 3/6/9/12/15% damage amp is a **dead no-op**.
- [x] **R — Shadow Assault (`TalonShadowAssault` / `TalonShadowAssaultToggle`):** Casts 8 outer + 8 half-angle blades (`Extra[3]`, `Extra[5]`), returns 8 via `Extra[4]` on stealth exit (indices match `Talon.ini`). Reads `CastRange[0]` (`575f`, correct ring radius; `CastRange1..5` in INI are 1200). Uses non-buff-scoped `SetStealthed`/`SetGhosted` (`TalonSpells.cs:535,541,565`). Note: `TalonShadowAssaultAnimBuff` swaps R to toggle for 0.5s CD; `TalonShadowAssaultBuff.OnDeactivate` cleanly restores R + CD.
- **Extras / Cross-Cutting:** `TalonKit` (`TalonSpells.cs:271-275`) holds 5 static non-thread-safe `Dictionary<uint, ...>` (`RakeOut`, `RakeBack`, `UltOut`, `UltBack`, `UltDamage`) with no cleanup on death/match end.
- **Pending To-Do:**
  - [x] **CRITICAL (verified in `AttackableUnit.cs:797-799`):** Move Cutthroat damage amplification (`TalonSpells.cs:466`) from `OnTakeDamage` (fires *after* HP is subtracted — currently a **dead no-op**) to `OnPreDamage`/`OnPreMitigationDamage`.
  - [x] Fix Rake bonus AD ratio from `0.3f` to `0.6f` per pass in `TalonSpells.cs:298`.
  - [x] Drive `TalonBleedBuff` max ticks and perception bubble duration from `bleedDuration` (`TalonSpells.cs:430,440`).
  - [x] Switch `TalonShadowAssaultBuff` stealth/ghost to buff-scoped `Buff.SetStatusEffect` (`TalonSpells.cs:535,541,565`).
  - [x] Guard `RakeHit`/`UltHit` against buildings/wards if needed and clear `TalonKit` static dictionaries on disconnect/match end (`TalonSpells.cs:271-275`).

---

### [ ] Taric (`Taric`)

- **Files:** 1 file, 483 lines (`Server/Content/Chronobreak-Scripts/Characters/Taric/TaricSpells.cs`)
- **Overview:** Core Q/W/E/R + Gemcraft passive implemented using INI data. Has two real bugs: **`ShatterAura` is applied to Taric himself causing self-referential armor feedback**, and **both `Gemcraft` and legacy `CharScriptTaric.OnHitUnit` refund Q cooldown on AA** (5s vs champions instead of 2s).
- **Status:** Needs fixes
- **Progress (2026-12-25): On `main`, awaiting play-test.** Commits: `eed512c7`, `b5aeedbf`.
  - Check in the game client: Global_Heal on self-cast Q; ShatterReady particle.
- [x] **Passive — Gemcraft (`TaricGemcraftBuff` / `Gemcraft`):** Post-spell AA deals 20% armor magic damage and reduces Q/W/E/R CDs by 2s (`TaricSpells.cs:316-336`). **Bug:** No exclusion for structures/wards/dead targets.
- [x] **Q — Imbue (`Imbue`):** Self-heal uses `Effect2 + AP * Coeff2 + bonusHP * (1 + Effect4/100)` (140% matches `Imbue.ini`); ally heal heals both. Missing `Global_Heal.troy` on self-cast. **MAJOR BUG (`TaricSpells.cs:474`):** `CharScriptTaric.OnHitUnit` still refunds `Imbue.ini`'s legacy `Effect3Amount[1]` (3s champs) / `Effect5Amount[1]` (1s non-champs) **on top of** Gemcraft's -2s, giving **5s Q refund on champion AA after a spell**!
- [x] **W — Shatter (`Shatter` / `ShatterSelfBonus` / `ShatterAura`):** **MAJOR BUG (`TaricSpells.cs:229,447`):** `CharScriptTaric.OnUpdateActions` calls `GetUnitsInArea(..., AffectFriends | AffectHeroes)` **without `NotAffectSelf`**, applying `ShatterAura` to Taric himself; `ShatterAura.OnUpdateStats` calls `IncFlatArmorMod(owner, GetArmor(taric) * percent)` reading `taric.Stats.Armor.Total` — a self-referential armor feedback loop! Also `ShatterSelfBonus` is re-added on a 1s poll after W comes off cooldown.
- [x] **E — Dazzle (`Dazzle`):** Distance-scaled damage (2x at ≤250u down to 1x at 625u) + `Effect2Amount` stun. Matches 4.20.
- [x] **R — Radiance (`TaricHammerSmash` / `Radiance` / `RadianceAura`):** Instant AoE magic damage + 10s AD/AP self-buff and 1000u ally aura (minions get 1/3 AD, 0 AP). Clean baseline.
- **Extras / Cross-Cutting:** `CharScriptTaric.OnDisconnect` (`TaricSpells.cs:478`) contains a leftover slot-6 inventory cast.
- **Pending To-Do:**
  - [x] Add `SpellDataFlags.NotAffectSelf` to `ShatterAura` query in `TaricSpells.cs:447` (or skip `unit == owner`) to stop self-referential armor feedback.
  - [x] Remove legacy Q CDR refund in `CharScriptTaric.OnHitUnit` (`TaricSpells.cs:456-475`) so Q only gets Gemcraft's 2s refund (verify vs desired 4.20 behavior).
  - [x] Exclude turrets/buildings/wards from `Gemcraft.OnHitUnit` (`TaricSpells.cs:316`).
  - [x] Add `Global_Heal.troy` on `Imbue` self-heal (`TaricSpells.cs:28-33`).

---

### [ ] Teemo (`Teemo`)

- **Files:** 1 file, 623 lines (`Server/Content/Chronobreak-Scripts/Characters/Teemo/TeemoSpells.cs`)
- **Overview:** Complete kit implemented from spell data with blind, Move Quick, Toxic Shot on-hit + DoT, Noxious Trap stealth/timer bar, and Camouflage. Notable issues: **post-4.20 mushroom bouncing (`TryBounce`)**, missing structure/ward guards on Toxic Shot, AS buff granted on death when Camouflage breaks, and stale buff metadata/textures.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Camouflage (`CamouflageStealth` / `CamouflageBuff`):** 2s standstill stealth + 3s +40% AS on break. **Bugs:** `CamouflageStealth.OnDeactivate` (`TeemoSpells.cs:527`) grants `CamouflageBuff` even when Teemo dies (missing `!IsDead(owner)`); `CamouflageBuff` has typo `BuffName = "CamoflagueBuff"` (`TeemoSpells.cs:489`) and wrong texture `"BlindMonk_BlindingStrike.dds"`; uses static non-thread-safe `BrokeAtByOwner` dict (`TeemoSpells.cs:501`) and non-buff-scoped `SetStealthed`.
- [x] **Q — Blinding Dart (`BlindingDart`):** Reads `Effect1 + AP * Coeff` and applies `CBProject-Converted`'s `Blind` buff for `Effect2Amount`. Clean baseline.
- [x] **W — Move Quick (`MoveQuick` / `TeemoMoveQuickSpeed` / `TeemoMoveQuickDebuff`):** Passive haste (10–26%) dropped for 5s on champ/turret damage; active doubles for 3s. Clean baseline.
- [ ] **E — Toxic Shot (`ToxicShot` / `ToxicShotAttack` / `ToxicShotParticle`):** **Bugs:** `ToxicShot.OnUpdateStats` (`TeemoSpells.cs:254`) calls `OverrideAutoAttack` on **every stat update tick**; `ToxicShot.OnHitUnit` only excludes `BaseTurret` and `owner.Team`, so poison + magic on-hit still apply to **inhibitors, nexus, and wards**. DoT uses `ExecutePeriodically(1, ref tick, false)` over 4.1s (4 clean ticks).
- [ ] **R — Noxious Trap (`BantamTrap` / `NoxiousTrap`):** **Patch mismatch (`TeemoSpells.cs:351,395,399`):** implements mushroom bouncing (`TryBounce()`, up to 8 bounces of 350u), which was added in **Patch 5.15, not 4.20**. Wrong `BuffTextureName = "Bowmaster_ArchersMark.dds"` (`TeemoSpells.cs:338`). Does not clamp `landing` to cast range (`230` in `BantamTrap.ini`), relies on engine. Trigger radius is hardcoded `160` (`BantamTrap.ini` `CastRadius=135`); explosion radius falls back to `450`. Uses `ManaPoints = 600` for timer bar (nice) and non-buff-scoped `SetStealthed`.
- **Extras / Cross-Cutting:** `CamouflageStealth.BrokeAtByOwner` (`TeemoSpells.cs:501`) is never cleaned up on disconnect/match end.
- **Pending To-Do:**
  - [ ] Decide whether to keep or remove Patch 5.15 mushroom bouncing (`TryBounce` at `TeemoSpells.cs:351,395,399`) for 4.20 fidelity.
  - [ ] Exclude `ObjBuilding` (inhibitors/nexus) and wards in `ToxicShot.OnHitUnit` (`TeemoSpells.cs:256`).
  - [ ] Stop calling `OverrideAutoAttack` inside `ToxicShot.OnUpdateStats` (`TeemoSpells.cs:254`).
  - [ ] Guard `CamouflageBuff` grant with `!IsDead(owner)` (`TeemoSpells.cs:527`) and fix `CamoflagueBuff` / `BlindMonk_BlindingStrike.dds` / `Bowmaster_ArchersMark.dds` metadata.
  - [ ] Switch `SetStealthed` calls to buff-scoped `Buff.SetStatusEffect` and clean up `BrokeAtByOwner`.

---

### [ ] Thresh (`Thresh`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `412` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Thresh/Spells/` · 6 `ExtraSpells` · 29 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Damnation (`ThreshPassiveSouls`):** Not implemented. Thresh can harvest the souls of enemies that die near him, permanently granting him Armor and Ability Power.
- [ ] **Q — Death Sentence (`ThreshQ`):** Not implemented (CD `10`, Cost `80/80/80/80/80`, Range `10000`).
- [ ] **W — Dark Passage (`ThreshW`):** Not implemented (CD `22`, Cost `50/55/60/65/70`, Range `950`).
- [ ] **E — Flay (`ThreshE`):** Not implemented (CD `9`, Cost `60/65/70/75/80`, Range `20000`).
- [ ] **R — The Box (`ThreshRPenta`):** Not implemented (CD `150`, Cost `100/100/100/100/100`, Range `850`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `ThreshQMissile`, `ThreshQPullMissile`, `ThreshPassiveSoulsVlad`, `ThreshWLanternOut`, `ThreshBasicAttack1SFast`, `ThreshEMissile1`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Thresh/Spells/`.
  - [ ] Implement `CharScriptThresh` + Passive (`Damnation`).
  - [ ] Implement Q (`ThreshQ`), W (`ThreshW`), E (`ThreshE`), and R (`ThreshRPenta`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Thresh"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Tristana (`Tristana`)

- **Files:** 1 file, 467 lines (`Server/Content/Chronobreak-Scripts/Characters/Tristana/TristanaSpells.cs`)
- **Overview:** Very clean Patch 4.20 implementation (old AP Tristana kit: Draw a Bead, 0-mana Rapid Fire, Rocket Jump reset, Explosive Shot passive/DoT, Buster Shot). Main real bugs are **Grievous Wounds only reducing HP regen instead of incoming healing**, E passive triggering on **all** kills instead of basic-attack kills, and potential extra DoT tick from `executeImmediately: true`.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Draw a Bead (`CharScriptTristana.OnUpdateStats`):** `+9` attack range per level after 1 (550 -> 703 at lvl 18). Exact 4.20.
- [x] **Q — Rapid Fire (`RapidFire`):** 5s +30/50/70/90/110% AS steroid. Exact 4.20.
- [x] **W — Rocket Jump (`RocketJump` / `RocketJumpSlow`):** 900u leap, AoE damage (`Effect1 + 0.8 AP`) + 60% slow on `OnMoveSuccess`/`OnMoveEnd` (guarded by `landed`), resets CD on champion kill/assist (`TristanaSpells.cs:420-455`).
- [ ] **E — Explosive Shot (`DetonatingShot` / `DetonatingShotGrievousWounds`):**
  - **Bug (`TristanaSpells.cs:347`):** `DetonatingShotGrievousWounds` only calls `IncPercentHPRegenMod(owner, -0.5f)` — does **not** override `OnHeal` to halve incoming heals/potions/lifesteal! Also has misleading `BuffName = "Internal_50MS"` (`TristanaSpells.cs:341`).
  - **Bug (`TristanaSpells.cs:330`):** `ExecutePeriodically(1.0f, ref lastTickTime, true)` over `5.0f` can fire 6 ticks instead of 5 (t = 0, 1, 2, 3, 4, 5).
  - **Bug (`TristanaSpells.cs:420`):** Passive explosion runs in `OnKill` (fires on W/R/E DoT kills too), whereas 4.20 specifies **basic attack** kills.
- [x] **R — Buster Shot (`BusterShot` / `BusterShotKnockback`):** Primary-target magic nuke (`Effect1 + 1.5 AP`) + 600/800/1000 knockback to primary and enemies within 200u. Exact 4.20. Minor: uses non-buff-scoped `SetCanAttack`/`SetCanCast`/`SetCanMove` (`TristanaSpells.cs:371-387`).
- **Pending To-Do:**
  - [ ] Implement `OnHeal` halving (50% reduction) in `DetonatingShotGrievousWounds` (`TristanaSpells.cs:339-348`) and fix `BuffName`.
  - [ ] Change `DetonatingShot` tick loop to guarantee exactly 5 ticks (`TristanaSpells.cs:330`).
  - [ ] Restrict E passive explosion in `CharScriptTristana.OnKill` to basic-attack kills if strict 4.20 parity is desired (`TristanaSpells.cs:420`).
  - [ ] Switch `BusterShotKnockback` status flags to buff-scoped `Buff.SetStatusEffect` (`TristanaSpells.cs:371-387`).

---

### [ ] Trundle (`Trundle`)

- **Files:** 1 file, 573 lines (`Server/Content/Chronobreak-Scripts/Characters/Trundle/TrundleSpells.cs`)
- **Overview:** Complete kit implemented from INI data (King's Tribute, Chomp, Frozen Domain, Pillar of Ice, Subjugate). Key issues: **`listening` HashSet memory leak in passive**, **missing Frozen Domain ground VFX**, wrong Xin Zhao icon on Pillar buffs, and missing structure/ward/miss guards on Q.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — King's Tribute (`TrundleDiseaseOverseer`):** Correct 2/3/4/5/6% scaling at levels 1/5/9/12/15. **Bug (`TrundleSpells.cs:522,536`):** `listening` `HashSet<uint>` never removes dead units, leaking NetIds all game; units that spawn and die between `OnUpdateActions` ticks can be missed.
- [x] **Q — Chomp (`TrundleTrollSmash` / `TrundleQ` / `TrundleQDebuff`):** Correct `Effect1 + totalAd * Effect3/100` damage, AD steal/shred, 0.1s 75% slow. Minor: `TrundleTrollSmash.OnUpdateStats` (`TrundleSpells.cs:184`) calls `OverrideAutoAttack` every stat tick; no turret/building/ward exclusion before applying `TrundleQDebuff` (`TrundleSpells.cs:51`).
- [ ] **W — Frozen Domain (`trundledesecrate` / `TrundleDesecrateBuffs`):** Correct distance-gated MS/AS/heal-amp (`OnHeal`). **Missing:** no ground zone particle (only self buffs `Trundle_W_Speed_buff.troy` / `Trundle_W_AttackSpeed_Buff.troy`). Uses `data.CastRadius[rank]` (`TrundleSpells.cs:72`) when `trundledesecrate.ini` only defines `CastRadius=750`.
- [ ] **E — Pillar of Ice (`TrundleCircle` / `TrundleCircleSlow` / `PillarExpirationTimer`):** Knockback + slow aura + expiration. Wrong `BuffTextureName = "XinZhao_CrescentSweep.dds"` on all 3 buffs (`TrundleSpells.cs:318,391,406`); uses `data.CastRadius[rank]` (`TrundleSpells.cs:99`, INI only has `CastRadius=125`); non-buff-scoped `SetInvulnerable`/`SetRooted`/`SetTargetable`; no epic-monster/unmovable guard on knockback dash.
- [ ] **R — Subjugate (`TrundlePain` / `TrundlePainShred` / `TrundlePainBuff`):** Half max-HP% drain up front + 4 ticks (`drain/8`), armor/MR steal ramping 50% -> 100% over `drainTime` (4s) via `lifeTime / drainSeconds` + linger. Clean math. Minor: tick doesn't guard `IsDead(attacker)` / `IsDead(owner)`.
- **Pending To-Do:**
  - [ ] Prune dead units from `TrundleDiseaseOverseer.listening` (`TrundleSpells.cs:522,536`) or use a global death listener.
  - [ ] Add Frozen Domain ground zone VFX in `TrundleDesecrateBuffs` (`TrundleSpells.cs:238`).
  - [ ] Exclude buildings/wards from `TrundleQDebuff` (`TrundleSpells.cs:51`) and stop calling `OverrideAutoAttack` in `TrundleTrollSmash.OnUpdateStats` (`TrundleSpells.cs:184`).
  - [ ] Replace `XinZhao_CrescentSweep.dds` on Pillar buffs (`TrundleSpells.cs:318,391,406`) and guard knockback against unmovable units.
  - [ ] Use `CastRadius[0]` (with fallback) for W/E (`TrundleSpells.cs:72,99`) and switch Pillar status flags to `Buff.SetStatusEffect`.

---

### [ ] Tryndamere (`Tryndamere`)

- **Files:** 1 file, 420 lines (`Server/Content/Chronobreak-Scripts/Characters/Tryndamere/TryndamereSpells.cs`)
- **Overview:** Clean, compact Patch 4.20 kit matching `Bloodlust.ini`, `MockingShout.ini`, `slashCast.ini`, and `UndyingRage.ini`. Only minor parity bugs found (Fury on Miss/Dodge, additive W slow, 20u radius diff, Undying Rage 1 HP vs 30/50/70 HP).
- **Status:** Solid baseline
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Battle Fury (`BattleFury`):** +0.35% crit/Fury, +5 AA / +10 crit / +10 kill, 5/s decay after 8s OOC, E CDR on crit (-2s champ / -1s non-champ). **Bug (`TryndamereSpells.cs:238`):** `OnHitUnit` does not check `hitResult is HIT_Miss or HIT_Dodge`, granting Fury even on missed/dodged swings.
- [ ] **Q — Bloodlust (`Bloodlust` + passive in `BattleFury`):** Active heal and passive flat/missing-HP AD match `Bloodlust.ini` exactly (`30..70 + 0.3 AP + fury * (0.5..2.3 + 0.012 AP)`).
- [x] **W — Mocking Shout (`MockingShout` / `MockingShoutAD` / `MockingShoutSlow`):** `IsBehind(enemy, owner)` verified correct (true when enemy faces away). Minor: radius is `850f` (`MockingShout.ini` `CastRadius=830`); slow uses **additive** `IncPercentMovementSpeedMod(owner, -slowPct)` (`TryndamereSpells.cs:312`) instead of `IncPercentMultiplicativeMovementSpeedMod`.
- [x] **E — Spinning Slash (`slashCast` / `TryndamereSlashActive`):** `baseDmg + 1.2 bonus AD + 1.0 AP`, +2 Fury per hit, ends on `OnMoveEnd`. Minor: no ward exclusion; uses `DarkChampion_attack_trail.troy`.
- [x] **R — Undying Rage (`UndyingRage` / `UndyingRageBuff`):** `CanCast() => true` (usable while CC'd), +50/75/100 Fury, 5s floor via `OnPreDamage`. Follows `UndyingRage.ini`'s `Effect2Level1..3Amount = 1` (`TryndamereSpells.cs:169,368,396-398`); note real LoL 4.20 minimum HP was `30/50/70`.
- **Extras / Cross-Cutting:** Leftover `OnDisconnect()` slot-6 cast (`TryndamereSpells.cs:412`).
- **Pending To-Do:**
  - [ ] Ignore `HIT_Miss` / `HIT_Dodge` in `BattleFury.OnHitUnit` (`TryndamereSpells.cs:238`).
  - [ ] Switch `MockingShoutSlow` to `IncPercentMultiplicativeMovementSpeedMod` (`TryndamereSpells.cs:312`) and align radius to `830f`.
  - [ ] Decide whether `UndyingRage` `minHp` should stay `1` (INI) or real 4.20 `30/50/70` (`TryndamereSpells.cs:169`).

---

### [ ] Twisted Fate (`TwistedFate`)

- **Files:** 1 file, 795 lines (`Server/Content/Chronobreak-Scripts/Characters/TwistedFate/TwistedFateSpells.cs`)
- **Overview:** Full kit implemented (Loaded Dice weighted roll, Wild Cards, cycling Pick a Card, Stacked Deck, Destiny/Gate). **Important ult findings relevant to reported post-ult lag/stuck behavior:** `Gate.OnDeactivate` teleports *before* `BuffManager.FinishRemoval` restores `CanMove | CanAttack`, `Gate` calls `RestoreDestinySlot` mid-`EndCast`, `Destiny` and `PickACard` **leave slots stuck if TF dies** (`OnDeactivate` only restores when `expired`), `GetNearestPassablePosition` is a no-op, and `RestoreDestinySlot` uses `60s` (from `Destiny.ini`) instead of Patch 4.20's `180/150/120s`.
- **Status:** Needs fixes (high priority for ult/slot-sticking)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `cdf0cc18`, `d08574a0`.
  - **Bug found in your play-test (2026-12-26), open:** after picking a card, the looping cards stay stuck on screen with the picked card on top. Fix after batch 8.
  - Still open: Cards against Banshee's Veil: the stun is blocked but the damage lands (cards are attack damage and Banshee's lets attack damage through). Sivir E blocks all of it; With crit, cards are tagged as a critical hit although they do not deal crit damage: may show crit text.
  - Play-test: (1) Lock a gold card and attack: 2s stun at max rank, and W goes on cooldown after the throw; (2) Cast R, then R again to teleport: you can move and cast normally right after; (3) Die while cards are shuffling or during R: W and R are normal after respawn.
  - Check in the game client: Gate slot swap/teleport feel (reported post-ult lag not reproduced headless); card visuals and W slot icons.
  - Audit claims below that testing or code reading disproved: Gate.OnDeactivate teleport ordering does not leave TF unable to move headless; Gate cannot be cast while silenced: engine already refuses it.
- [x] **Passive — Loaded Dice (`CharScriptTwistedFate.OnKill`):** 1–6 bonus gold weighted toward 6 (1/3 chance for 6, 2/15 each for 1–5). Exact 4.20.
- [x] **Q — Wild Cards (`WildCards` / `SealFateMissile`):** 3 cards at ±28°/0° via `Extra[6]` (`SealFateMissile` matches `TwistedFate.ini`), deduplicated by `WildCardHits`.
- [ ] **W — Pick a Card (`PickACard` / `Blue/Red/GoldCardLock` / `Attack`):** 0.515s shuffle cycle, bot auto-pick, damage/mana/slow/stun match `PickACard.ini`. **Bugs:**
  - `PickACard.OnDeactivate` only restores slot 1 to `PickACard` + CD when `expired` (`TwistedFateSpells.cs:468-475` — wait: death while shuffling leaves slot 1 stuck on `*CardLock`!).
  - Blue card misses `BreakSpellShields`.
  - `GoldCardStun` uses non-buff-scoped `SetStunned(true/false)` (`TwistedFateSpells.cs:620-621`).
  - `CardPreAttackBase.OnLaunchAttack` consumes card on AA launch (lost if target dies/AA cancelled mid-flight).
- [x] **E — Stacked Deck (`CardmasterStack` / `CharScriptTwistedFate`):** +10–30% AS + every 4th AA magic proc (skips buildings). Unused duplicate `StackBonusDamage` field at `TwistedFateSpells.cs:764`.
- [x] **R — Destiny / Gate (`Destiny` / `Gate`) — post-ult stuck/lag audit:**
  1. **`TwistedFateSpells.cs:725,753` + `BuffManager.cs:624-638`:** `Gate.OnDeactivate` runs `TeleportToPosition(owner, destination)` (`repath = false`, calls `StopMovement()`, sets `_teleportedDuringThisFrame = true`) **BEFORE** `BuffManager.FinishRemoval` calls `_owner.UpdateBuffEffects()`! During teleport, TF still has `CanMove | CanAttack` disabled and `StopMovement()` halts him with no repath.
  2. **`TwistedFateSpells.cs:441`:** `Gate.SelfExecute` calls `TwistedFateKit.RestoreDestinySlot(owner)` **immediately on cast**, replacing slot 3 (`Gate`) with `Destiny` via `SetSpell` **while `Gate` is still mid-`EndCast`**, before the 1.5s channel finishes.
  3. **`TwistedFateSpells.cs:667`:** `Destiny.OnDeactivate` only calls `RestoreDestinySlot(tf)` when `expired` — **if TF dies during `Destiny` (before casting `Gate`), slot 3 stays stuck as `Gate` after respawn!**
  4. **`TwistedFateSpells.cs:426`:** `Gate.CanCast()` only checks `GetCanMove(owner)` — does not check `GetCanCast(owner)` / silence / stun / suppression.
  5. **`TwistedFateSpells.cs:436`:** Calls `GetNearestPassablePosition(owner, targetPos)`, which is a **no-op** in `Functions.cs:1797` (`return position;`).
  6. **`TwistedFateSpells.cs:730`:** `Gate.OnAllowAdd` calls `SpellBuffRemoveCurrent(owner)` re-entrantly from inside `BuffManager.OnAllowAdd` when CC hits.
  7. **`TwistedFateSpells.cs:184`:** `RestoreDestinySlot` hardcodes `baseCd = 60f * (1f + GetPercentCooldownMod(tf))` (matches `Destiny.ini` `Cooldown1..3=60`, **NOT Patch 4.20's real `180/150/120`s**).
  8. **Missing range cap:** `Gate.SelfExecute` has no 5500u clamp (`Gate.ini` `CastRange=25000`, so Gate is global instead of 4.20's 5500 range).
  9. Minor: `Destiny_marker` (`TwistedFateSpells.cs:686`) hardcodes bubble duration `10f` instead of rank duration `6/8/10f` (removed on deactivate). `Buffs.Gate` uses `Cardmaster_Premonition.dds` (`TwistedFateSpells.cs:711`) and seals Summoner slots 0 & 1 (`ConvertAPISlot` verified correct).
- **Extras / Cross-Cutting:** `TwistedFateKit.States` (`Dictionary<uint, State>`) is static, non-thread-safe, and never cleaned up.
- **Pending To-Do:**
  - [ ] Fix `Gate.OnDeactivate` ordering / movement reset so `CanMove | CanAttack` are restored cleanly around `TeleportToPosition` and verify client sync (`TwistedFateSpells.cs:725,753`).
  - [x] Defer `RestoreDestinySlot(owner)` until after `Gate` finishes `EndCast` (or avoid swapping slot 3 inside `SelfExecute` at `TwistedFateSpells.cs:441`), and restore slot 3 / slot 1 on death (`OnDeactivate` when `!expired` at `TwistedFateSpells.cs:468,667`).
  - [x] Add `GetCanCast(owner)` check to `Gate.CanCast()` (`TwistedFateSpells.cs:426`) and 5500u range clamp if targeting strict 4.20.
  - [x] Destiny's cooldown: kept at 60 s by the 60 second rule.
  - [x] Add `BreakSpellShields` on Blue card, switch `GoldCardStun` to `Buff.SetStatusEffect`, remove unused `StackBonusDamage` (`TwistedFateSpells.cs:764`), and clean up `TwistedFateKit.States`.

---

### [ ] Twitch (`Twitch`)

- **Files:** 1 file, 639 lines (`Server/Content/Chronobreak-Scripts/Characters/Twitch/TwitchSpells.cs`)
- **Overview:** Complete 4.20 kit implemented (Deadly Venom, Ambush fade-delay stealth, Venom Cask, Contaminate, Rat-Ta-Tat-Tat piercing bolts). **Two critical bugs found in R (`TwitchSprayandPrayAttack`)**: passing `spellDamageRatio = 1` adds **100% AP as physical damage** to every ult auto-attack, and static per-owner hit tracking breaks when multiple bolts are in flight simultaneously.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 3).** Reviewed. Commits: `9da746a9`, `8e4241c0`.
  - Play-test: (1) Stack poison, then E; (2) R and shoot through a line of enemies; (3) W: the cask lands and slows, with no odd object on the ground.
  - Please confirm: E bot cast logic (BotWantsCast).
  - Check in the game client: W cask visual and hidden landing marker; R bolt visuals; R attacking turrets (lab turret takes no attack damage); Q stealth visuals.
  - Audit claims below that testing or code reading disproved: Q non-buff-scoped SetStealthed: already handled by the engine.
- [x] **Passive — Deadly Venom (`TwitchDeadlyVenomMarker` / `DeadlyVenom`):** 2/3/4/5/6 true damage/stack/sec at levels 1/5/9/13/17, max 6 stacks, excludes buildings (`TwitchSpells.cs:23,39`). Exact 4.20.
- [x] **Q — Ambush (`TwitchHideInShadows` / `Delay` / `Buff`):** 1.5s fade delay (capped 6s when taking damage), 4–8s stealth + 20% MS, 5s +30–70% AS on exit. Minor: uses non-buff-scoped `SetStealthed` (`TwitchSpells.cs:463,470`).
- [x] **W — Venom Cask (`TwitchVenomCask` / `TwitchVenomCaskMissile`):** 900u clamp, visual missile via `Extra[1]`, timer AoE applying 2 stacks + slow (`TwitchSpells.cs:139`). No `BreakSpellShields` on cask hit.
- [x] **E — Contaminate (`TwitchExpunge` / `TwitchEParticle`):** `CanCast` checks 1200u for Venom; damage `Effect2 + stacks * (Effect1 + 0.25 bonus AD + 0.2 AP)` matches 4.20.
- [x] **R — Rat-Ta-Tat-Tat (`TwitchFullAutomatic` / `TwitchSprayandPrayAttack`):**
  - **CRITICAL BUG (`TwitchSpells.cs:305`):** Calls `ApplyDamage(attacker, target, baseDamage, DAMAGE_TYPE_PHYSICAL, DAMAGE_SOURCE_ATTACK, multiplier, 1, 1, ...)`. In `Functions.cs:572`, arg 7 is **`spellDamageRatio`**, so every ult AA adds **100% of Twitch's AP** as physical damage!
  - **MAJOR BUG (`TwitchSpells.cs:20-21,278-298`):** `UltBoltHitIndex` and `UltBoltHitTargets` are static dicts keyed only by `owner.NetId`, **not per-missile**. Firing Bolt #2 before Bolt #1 finishes piercing resets both dicts mid-flight, letting Bolt #1 double-hit targets and reset its damage falloff back to 100%!
  - **Bug (`TwitchSpells.cs:281-306`):** `TargetExecute` does not check `hitResult is HIT_Miss or HIT_Dodge`.
- **Pending To-Do:**
  - [x] Fix `spellDamageRatio` from `1` to `0` in `TwitchSprayandPrayAttack.TargetExecute` (`TwitchSpells.cs:305`).
  - [x] Key `UltBoltHitIndex` and `UltBoltHitTargets` by missile `NetId` (and remove on missile end) instead of `owner.NetId` (`TwitchSpells.cs:20-21,278-298`).
  - [x] Add `HIT_Miss` / `HIT_Dodge` guard in `TwitchSprayandPrayAttack.TargetExecute` and switch `TwitchHideInShadows` to `Buff.SetStatusEffect`.

---

### [ ] Udyr (`Udyr`)

- **Files:** 1 file, 706 lines (`Server/Content/Chronobreak-Scripts/Characters/Udyr/UdyrSpells.cs`)
- **Overview:** All 4 stances, Monkey's Agility passive, and extra-slot auto-attack wiring match `Udyr.ini` (`ExtraSpell1..5` = indices 0..4). Confirmed missing particle `PhoenixBreath_cas.troy`, missing Miss/Dodge checks on all 4 stance attacks + Tiger shred, potential extra ticks on Q bleed / R pulse, and CDR wrongly affecting the stance global lockout.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 4).** Reviewed. Commits: `0e477fd4`, `5f7d1d52`.
  - Play-test: (1) Each stance changes the look and the attacks; (2) Bear stance stuns an enemy for one second, then not again for five seconds; (3) Phoenix stance burns around Udyr and breathes fire on the first and every third attack.
  - Check in the game client: Stance model and attack swaps after several stance changes, including recasting the same stance; Phoenix breath cast particle.
  - Audit claims below that testing or code reading disproved: Q bleed ticks 4 times and R pulses 5 times, no extra tick; CDR-scaled 1.5s stance lockout is what the original Riot-converted script does; kept; Bear stun per-target 5s matches the original script; plan's 6s not applied; RemoveShield wipe already fixed in the engine.
- [x] **Passive — Monkey's Agility (`UdyrPassiveBuff` / `UdyrMonkeyAgilityBuff`):** +10% AS / +5 MS up to 3 stacks for 5s on stance cast. Clean.
- [x] **Q — Tiger Stance (`UdyrTigerStance` / `UdyrTigerAttack` / `UdyrTigerShred` / `UdyrTigerPunchBleed`):** Reads `Effect1..4` from `UdyrTigerStance.ini`. **Bugs:** `UdyrTigerAttack` and `UdyrTigerShred.OnHitUnit` lack `HIT_Miss`/`HIT_Dodge` guards; `UdyrTigerPunchBleed` uses `ExecutePeriodically(0.5f, ref tickTimer, true)` over 2s (`UdyrSpells.cs:385`), risking 5 ticks instead of 4 (125% damage).
- [x] **W — Turtle Stance (`UdyrTurtleStance` / `UdyrTurtleAttack` / `UdyrTurtleActivation`):** Shield tracked via `IncreaseShield`/`ReduceShield`/`RemoveShield`. **Bugs:** `UdyrTurtleAttack` lacks `HIT_Miss`/`HIT_Dodge` guard; `UdyrTurtleStance.OnPreDealDamage` (`UdyrSpells.cs:425`) heals pre-mitigation and doesn't exclude turrets/structures.
- [x] **E — Bear Stance (`UdyrBearStance` / `UdyrBearAttack` / `UdyrBearActivation` / `UdyrBearStunCheck`):** **Bugs:** `UdyrBearAttack` lacks `HIT_Miss`/`HIT_Dodge` guard; `UdyrBearStunCheck` lasts 5s (Patch 4.20 per-target CD is 6s); `UdyrBearActivation` uses non-buff-scoped `SetGhosted` (`UdyrSpells.cs:548,554,560`). Note `PushCharacterData("Udyr", owner, false)` at `UdyrSpells.cs:512` (switches model back to base Udyr).
- [x] **R — Phoenix Stance (`UdyrPhoenixStance` / `UdyrPhoenixAttack` / `UdyrPhoenixBreath` / `UdyrPhoenixActivation`):**
  - **CONFIRMED MISSING PARTICLE (`UdyrSpells.cs:235`):** `"PhoenixBreath_cas.troy"` is missing from `Server/Content` — real filename is **`"Udyr_PhoenixBreath_cas.troy"`** (verified present).
  - **Bugs:** `UdyrPhoenixAttack` (`UdyrSpells.cs:229-230`) lacks `HIT_Miss`/`HIT_Dodge` and `BaseTurret` guards (so blind/turrets still advance `charVars.Count` and fire breath); `UdyrPhoenixActivation` uses `ExecutePeriodically(1, ref tickTimer, true)` over 5s (`UdyrSpells.cs:624`), risking 6 ticks instead of 5, and doesn't guard `!IsDead(owner)`.
- **Extras / Cross-Cutting:** `UdyrStance.LockOthers` (`UdyrSpells.cs:15`) scales the 1.5s stance lockout with CDR (`(1f + GetPercentCooldownMod(owner)) * 1.5f`) — in 4.20 the global stance CD (2s) was flat and unreduced by CDR.
- **Pending To-Do:**
  - [x] Replace 4-arg `RemoveShield(owner, shield, true, true)` (`UdyrSpells.cs:473`), which wipes **all** physical+magical shields on Udyr (`Functions.cs:2027-2034`).
  - [x] Fix `"PhoenixBreath_cas.troy"` -> `"Udyr_PhoenixBreath_cas.troy"` (`UdyrSpells.cs:235`).
  - [x] Add `HIT_Miss`/`HIT_Dodge` checks in `UdyrTigerAttack`, `UdyrTigerShred`, `UdyrTurtleAttack`, `UdyrBearAttack`, `UdyrPhoenixAttack` (and `BaseTurret` guard on Phoenix count + Turtle lifesteal).
  - [x] Fix `ExecutePeriodically(..., true)` extra-tick risk in `UdyrTigerPunchBleed` (`UdyrSpells.cs:385`) and `UdyrPhoenixActivation` (`UdyrSpells.cs:624`).
  - [x] Make `UdyrStance.LockOthers` flat (not CDR-scaled; `UdyrSpells.cs:15`), switch `SetGhosted` to `Buff.SetStatusEffect`, and consider post-mitigation Turtle lifesteal.

---

### [ ] Urgot (`Urgot`)

- **Files:** 1 file, 512 lines (`Server/Content/Chronobreak-Scripts/Characters/Urgot/UrgotSpells.cs`)
- **Overview:** Very solid Patch 4.20 implementation (old Urgot kit: Zaun-Touched passive, lock-on Acid Hunter with 50% mana refund on kill, Terror Capacitor shield+slow, Noxian Corrosive Charge armor shred, Hyper-Kinetic Position Reverser swap). Minor issues: potential 11th DoT tick on E, non-buff-scoped CC flags on R, and re-entrant removal in `OnAllowAdd`.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Zaun-Touched Bolt Augmenter (`UrgotEntropyDebuff`):** 15% damage reduction on AA & Q for 2.5s (skips buildings). Clean.
- [x] **Q — Acid Hunter (`UrgotHeatseekingMissile` / `LineMissile` / `HomeMissile`):** Lock-on within 350u of cursor / 1200u of Urgot (prioritizes champs), line missile otherwise; `10..130 + 0.85 total AD`; refunds 20 mana (50% of 40) on kill (`UrgotSpells.cs:58`). Clean.
- [x] **W — Terror Capacitor (`UrgotTerrorCapacitorActive2` / `UrgotSlow`):** `80..280 + 0.8 AP` 7s shield; breaks early when `shield.Amount <= 0f`, stopping AA/Q slow. Clean.
- [ ] **E — Noxian Corrosive Charge (`UrgotPlasmaGrenade` / `UrgotCorrosiveDebuff`):** `75..295 + 0.60 bonus AD` (`UrgotSpells.cs:224`; matches real 4.20 even though `UrgotPlasmaGrenade.ini` has `Coefficient=0.7`), -12..20% armor shred. **Minor bugs:** no visual grenade missile (cast FX + timer explosion); `ExecutePeriodically(0.5f, ref lastTick, true)` over 5s (`UrgotSpells.cs:390`) can fire 11 ticks instead of 10 (110% damage).
- [ ] **R — Hyper-Kinetic Position Reverser (`UrgotSwap2` / `UrgotSwapDef` / `UrgotSwapTarget` / `UrgotSwapChannel`):** `UrgotSwap2.ini` gives 550/700/850 range; grants +60/90/120 Armor/MR for 5s, 1s suppression channel, swaps positions, applies 40% slow for 3s. **Bugs:** non-buff-scoped `SetSuppressed` / `SetCanMove` / `SetCanAttack` / `SetCanCast` (`UrgotSpells.cs:431-432,453-470`); `UrgotSwapChannel.OnAllowAdd` calls `SpellBuffRemoveCurrent(owner)` re-entrantly (`UrgotSpells.cs:458`); does not seal summoner spells during channel.
- **Pending To-Do:**
  - [ ] Fix `UrgotCorrosiveDebuff` tick loop to guarantee exactly 10 ticks (`UrgotSpells.cs:390`).
  - [ ] Switch `UrgotSwapTarget` and `UrgotSwapChannel` status flags to buff-scoped `Buff.SetStatusEffect` (`UrgotSpells.cs:431-432,453-470`).
  - [ ] Optional: add visual missile for `UrgotPlasmaGrenade` and seal summoner spells during `UrgotSwapChannel`.

---

### [ ] Varus (`Varus`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `110` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 4 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Living Vengeance (`VarusPassiveBuff`):** Not implemented. On kill or assist, Varus temporarily gains Attack Speed. This bonus is larger if the enemy is a champion.
- [ ] **Q — Piercing Arrow (`VarusQ`):** Not implemented.
- [ ] **W — Blighted Quiver (`VarusW`):** Not implemented.
- [ ] **E — Hail of Arrows (`VarusE`):** Not implemented.
- [ ] **R — Chain of Corruption (`VarusR`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `VarusQMissile`, `VarusEMissile`, `VarusEMissileDummy`, `VarusRMissile`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptVarus` + Passive (`Living Vengeance`).
  - [ ] Implement Q (`VarusQ`), W (`VarusW`), E (`VarusE`), and R (`VarusR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Varus"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Vayne (`Vayne`)

- **Files:** 1 file, 624 lines (`Server/Content/Chronobreak-Scripts/Characters/Vayne/VayneSpells.cs`)
- **Overview:** Complete 4.20 kit with matching `ExtraSpell` indices (`Extra[1]`=`VayneCondemnMissile`, `Extra[2]`=`VayneTumbleAttack`, `Extra[4]`=`VayneUltAttack`, `Extra[5]`=`VayneTumbleUltAttack`). Real bugs: **global static `VayneCondemnCast.From`**, **`SpellBuffClear` wiping all Vaynes' Silver Bolts stacks**, `VayneInquisitionStealth` not breaking on spell cast, missing building/ward/spellshield guards on Condemn, and `OverrideAutoAttack` called every stat tick.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Night Hunter (`VayneNightHunter` / `CharScriptVayne`):** +30 MS (+90 during R) toward enemy champions in front within 2000u. Comment at `VayneSpells.cs:600` notes `CanSeeTarget` always returns true, so fog-of-war/stealthed enemies still trigger it.
- [ ] **Q — Tumble (`VayneTumble` / `VayneTumbleBonus` / `VayneInquisitionStealth`):** 300u roll + empowered AA (`Effect2`% total AD), CD starts on buff deactivate. **Bugs:** `VayneTumbleBonus.OnUpdateStats` (`VayneSpells.cs:352`) and `VayneInquisition.OnUpdateStats` (`VayneSpells.cs:518,522`) call `OverrideAutoAttack` every stat tick; `VayneInquisitionStealth` (`VayneSpells.cs:539-554`) uses non-buff-scoped `SetStealthed` and only breaks on `OnLaunchAttack`, not `OnSpellCast`.
- [ ] **W — Silver Bolts (`VayneSilverBolts` / `VayneSilverDebuff` / `VayneSilveredDebuff`):** 4–8% max HP + 20–60 true damage (capped 200 vs `TEAM_NEUTRAL`). **Bugs:** static non-thread-safe `LastTarget` dict (`VayneSpells.cs:358`) with no cleanup; `SpellBuffClear(previous, nameof(VayneSilverDebuff))` (`VayneSpells.cs:380,385`) wipes **every** Vayne's stacks on the target rather than only this caster's!
- [ ] **E — Condemn (`VayneCondemn` / `VayneCondemnMissile` / `VayneCondemnAALock`):** **Bugs:** `Buffs.VayneCondemnCast.From` (`VayneSpells.cs:261`) is a single global `static Vector3` (collides if two Vaynes condemn at once); missing `ObjBuilding`/ward exclusions (only excludes `BaseTurret`); no `BreakSpellShields`; hardcoded `0.2f` wall-stun timer (`VayneSpells.cs:204`) regardless of push distance; `VayneCondemnAALock` uses non-buff-scoped `SetCanAttack` (`VayneSpells.cs:454-464`).
- [x] **R — Final Hour (`VayneInquisition`):** +30/50/70 AD, 8/10/12s, 1s Tumble stealth, anim overrides. Clean numbers.
- **Pending To-Do:**
  - [ ] Replace global `VayneCondemnCast.From` with per-cast/per-caster state (`VayneSpells.cs:261`).
  - [ ] Scope Silver Bolts stack removal to this caster (not `SpellBuffClear`) and clean up `LastTarget` (`VayneSpells.cs:358,380,385`).
  - [ ] Add `ObjBuilding`/ward exclusions and `BreakSpellShields` to `VayneCondemnMissile`, and compute wall-stun timer from `travel / 2500f` (`VayneSpells.cs:204`).
  - [ ] Stop calling `OverrideAutoAttack` every tick in `OnUpdateStats` (`VayneSpells.cs:352,518,522`), break `VayneInquisitionStealth` on spell casts, and switch `SetStealthed`/`SetCanAttack` to `Buff.SetStatusEffect`.

---

### [ ] Veigar (`Veigar`)

- **Files:** 1 file, 428 lines (`Server/Content/Chronobreak-Scripts/Characters/Veigar/VeigarSpells.cs`)
- **Overview:** Faithful Patch 4.20 Veigar (point-and-click Baleful Strike, instant 3s Event Horizon cage, 0.8× target AP Primordial Burst). Clean overall, with a few concrete gaps: **missing `ChampionChampionDelta` and `APBonusDamageToTowers` buffs**, fast dashes can tunnel through E's 55u perimeter check, and a static `Instances` dictionary in Q passive.
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Equilibrium (`VeigarEquilibrium`):** +1% mana regen per 1% missing mana (`VeigarSpells.cs:180`). Exact 4.20.
- [x] **Q — Baleful Strike (`VeigarBalefulStrike` / `VeigarBalefulStrikePassive`):** Single-target `80..260 + 0.6 AP`, +1 AP on unit kill (+2 champ / Siege / Super / neutral ≥900 max HP), plus `Effect2Amount` (1–5) AP on champion kill/assist from any source. Exact 4.20. **Minor:** static non-thread-safe `Instances` dict (`VeigarSpells.cs:200`).
- [x] **W — Dark Matter (`VeigarDarkMatter` / `VeigarDarkMatterDelay`):** 1.2s delay, 225u radius, `120..320 + 1.0 AP`, uses `TestCubeRender` (verified present). Clean.
- [ ] **E — Event Horizon (`VeigarEventHorizon` / `VeigarEventHorizonZone`):** Instant 3s 350u cage interrupting dashes via `unit.SetDashingState(false)`. **Bug (`VeigarSpells.cs:346,381,393`):** perimeter check tests `MathF.Abs(dist - radius) <= 55f` once per tick — dashes moving >110u/tick can tunnel through without getting stunned. Note `VeigarEventHorizon.ini` has `CastRange=650`, `CastRange1..5=600`.
- [x] **R — Primordial Burst (`VeigarPrimordialBurst`):** `250/375/500 + 1.2 * Veigar AP + 0.8 * target AP`. Exact 4.20. Minor: no `IsDead(target)` or `Champion` guard in `TargetExecute` (`VeigarSpells.cs:146`, relies on INI flags).
- **Extras / Cross-Cutting:** `CharScriptVeigar.OnActivate` (`VeigarSpells.cs:424-426`) is **missing** `ChampionChampionDelta` and `APBonusDamageToTowers` buffs (present on all other 12 champions in this batch).
- **Pending To-Do:**
  - [ ] Add `APBonusDamageToTowers` and `ChampionChampionDelta` to `CharScriptVeigar.OnActivate` (`VeigarSpells.cs:424`).
  - [ ] Track previous-tick radius in `VeigarEventHorizonZone` (`VeigarSpells.cs:381-393`) so fast dashes cannot tunnel across the ring.
  - [ ] Add `IsDead(target)` guard to `VeigarPrimordialBurst` and consider replacing static `VeigarBalefulStrikePassive.Instances` (`VeigarSpells.cs:200`) with buff lookup.

---

### [ ] Vel'Koz (`Velkoz`)

- **Files:** 9 files, ~1,227 lines (`Characters/Velkoz`)
- **Overview:** Full Patch 4.20 kit is implemented with accurate base numbers, ratios, ammo system, Q split swap, and bot beam sweep. Main gaps are the missing `VelkozResearchProc` ExtraSpell, server-side Q missile continuing after manual split (can hit unintended targets), static beam FX that never rotates, and uncleaned static `ActiveQ` state/particles.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Organic Deconstruction (`VelkozPassive` / `VelkozResearchStack`):** 3-stack true damage (`25 + 10*lvl`) and 7s duration with AA refresh match 4.20 (`VelkozPackage.cs:35–62`, `CharScriptVelkoz.cs:41–58`). **Gaps:** `ExtraSpell4=VelkozResearchProc` is completely missing (no file in `Chronobreak-Scripts` or `CBProject-Converted`; damage is applied inline); `CharScriptVelkoz.OnHitUnit` (`:44`) omits `ObjBuilding` guard (inconsistent with `ApplyResearchStack`).
- [ ] **Q — Plasma Fission (`VelkozQ`):** Damage (`80/120/160/200/240 + 0.6 AP`), decaying 70% slow (`1.0–2.0s`), 1050 range, 900 split range, and `SetSpell` swap to `VelkozQSplitActivate` match 4.20 (`VelkozPackage.cs:74–216`, `VelkozQ.cs:20–72`). **Bugs:** (1) `TriggerQSplit` (`VelkozPackage.cs:131`) only sends `NotifyDestroyClientMissile(missile)` without destroying the server-side missile, and `VelkozQMissile.TargetExecute` (`VelkozQMissile.cs:36–46`) doesn't check `state.SplitDone`—so a manually split missile can keep colliding on the server and damaging a new target; (2) `velkoz_base_q_endindicator.troy` (`VelkozQ.cs:49–61`) and `splitFx` (`VelkozPackage.cs:136–148`) spawn with no lifetime/`SetToRemove()`.
- [ ] **W — Void Rift (`VelkozW`):** 2-charge ammo system (18–14s w/ CDR), initial `30–110 + 0.25 AP`, detonation `45–165 + 0.375 AP` at 0.75s, width `87.5` match 4.20 (`VelkozW.cs:23–163`). **Bugs:** `explodeFx` (`VelkozW.cs:100–115`) spawned 5× with no lifetime/`SetToRemove()`; `GetUnitsInArea` radius `620f` (`VelkozW.cs:119`) is tight at the very tip (`525 + 87.5 + targetRadius` can exceed 620); `VelkozWMissile.TargetExecute` (`:149`) reads live slot rank instead of cast rank and omits `BaseTurret`/`ObjBuilding`/ward guards.
- [ ] **E — Tectonic Disruption (`VelkozE`):** `70–190 + 0.5 AP`, 0.75s knockup, 225 radius, 850 display range, close-range pushback (`VelkozE.cs:21–114`). **Bugs:** Fixed `0.5s` delay (`:73`) vs ~0.75s real 4.20; `explo` FX (`:78–90`) has no lifetime/`SetToRemove()`; `VelkozEStun.OnDeactivate` (`CharScriptVelkoz.cs:256–262`) unconditionally restores `SetCanAttack/Cast/Move(true)` (clobbers overlapping CC).
- [ ] **R — Life Form Disintegration Ray (`VelkozR`):** `500/700/900 + 0.6 AP` over 10 ticks (0.25s), 1550 length, 20% slow for 1s, stacks passive every 0.5s (`VelkozR.cs:110–155`). **Bugs:** (1) `SpawnBeamFx` (`:157–169`) spawns beam emitters once at cast time and never updates orientation when `beamDir` sweeps; (2) human cursor tracking reads `spell.CurrentCastInfo.TargetPosition` (`:59–66`), which is unverified/likely frozen unless the engine refreshes it during channel; (3) `ChannelDuration = 2.5f` (`:30`) vs `2.6` in `VelkozR.ini`; (4) no recast-to-cancel handler (mentioned in 4.20 tooltip).
- **Extras / Cross-Cutting:** `VelkozPackage.ActiveQ` (`VelkozPackage.cs:32`) is a static `ConcurrentDictionary<uint, VelkozQState>` never cleared on death/disconnect/end of game.
- **Pending To-Do:**
  - [ ] Add `ExtraSpell4` `VelkozResearchProc` script and route passive proc through it if required (`Velkoz.ini`, `VelkozPackage.cs:35`).
  - [ ] Guard `VelkozQMissile.TargetExecute` with `if (state is null || state.SplitDone) return;` and stop/remove server missile in `TriggerQSplit` (`VelkozQMissile.cs:36`, `VelkozPackage.cs:131`).
  - [ ] Give `endindicator`, `splitFx`, `explodeFx`, and `explo` finite lifetimes or remove them cleanly (`VelkozQ.cs:49`, `VelkozPackage.cs:136`, `VelkozW.cs:100`, `VelkozE.cs:78`).
  - [ ] Remove `ActiveQ[owner.NetId]` on disconnect/cleanup (`VelkozPackage.cs:32`).
  - [ ] Add overlapping-CC safety for `VelkozEStun` (`CharScriptVelkoz.cs:256`) and verify human cursor tracking + recast-cancel for `VelkozR` (`VelkozR.cs:59`).
  - [ ] Widen `VelkozW` detonation query radius from `620f` to `~680f` (`VelkozW.cs:119`) and snapshot W rank at cast (`VelkozW.cs:149`).

---

### [ ] Vi (`Vi`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `254` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Vi/Spells/` · 6 `ExtraSpells` · 15 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Blast Shield (`ViPassiveMarker`):** Not implemented. Vi charges a shield over time. The shield can be activated by hitting an enemy with an ability.
- [ ] **Q — Vault Breaker (`ViQ`):** Not implemented (CD `18/15.5/13/10.5/8`, Cost `50/60/70/80/90`, Range `250`).
- [ ] **W — Denting Blows (`ViW`):** Not implemented (CD `0/0/0/0/0`, Cost `0/0/0/0/0`, Range `10000`).
- [ ] **E — Excessive Force (`ViE`):** Not implemented (CD `1`, Cost `60/60/60/60/60`, Range `400`).
- [ ] **R — Assault and Battery (`ViR`):** Not implemented (CD `150/115/80`, Cost `100/125/150/100/100`, Range `800`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `ViQMissile`, `ViRMissile`, `ViEArea`, `ViRDunk`, `ViEAttack`, `ViEFx`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Vi/Spells/`.
  - [ ] Implement `CharScriptVi` + Passive (`Blast Shield`).
  - [ ] Implement Q (`ViQ`), W (`ViW`), E (`ViE`), and R (`ViR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Vi"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Viktor (`Viktor`)

- **Files:** 1 file, ~850 lines (`Characters/Viktor/ViktorSpells.cs`)
- **Overview:** Patch 4.17/4.20 reworked Viktor kit (Q shield + Discharge AA, W stacking stun + Implosion, E drag-ray + Aftershock, R initial burst/silence + moving storm). Main issues are missing Hex Core starter/upgrade wiring, R timer premature reset on death, unremoved zone/storm particles, uncleaned static dictionaries, and stubbed `ViktorDeathRayMissile2`.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Glorious Evolution (`CharScriptViktor` / `ViktorKit`):** `CharScriptViktor` (`:842–850`) does **not** grant Prototype Hex Core (`3200`) on `OnActivate()`. No item-upgrade script exists to grant `ViktorQAug`/`WAug`/`EAug`/combo buffs when upgrading mk-1/mk-2; `HasAugmentQ/E` (`:54–88`) blindly fall back to assuming **E** on mk-1 (`3196`) and **Q+E** on mk-2 (`3197`), breaking player augment choices.
- [ ] **Q — Siphon Power (`ViktorPowerTransfer` / `ViktorQBuff`):** Numbers match 4.20 (`40–120 + 0.2 AP`, shield `30–110 + 0.2 AP` for 2.5s, empowered AA `20–210 + 1.0 AD + 0.5 AP`, Turbocharge `+30% MS`). **Bugs:** Shield/MS granted immediately in `SelfExecute` (`:111–118`) before missile hit; `ViktorQBuff` (`:163–172`) guards buildings but not wards, and uses `DAMAGE_SOURCE_SPELL` (skips AA on-hits/lifesteal/crit).
- [ ] **W — Gravity Field (`ViktorGravitonField`):** Slow `28–44%`, 3 stacks -> 1.5s stun, 4s zone, Implosion pull (`:178–200`, `:565–637`). **Bugs:** `center` isn't clamped to `700` cast range (`:192`); `Viktor_Catalyst_green.troy` (`:587`) is never removed on deactivate and has no enemy red variant; first tick is delayed 0.5s (`now - lastTick < 0.5f`, `:594`).
- [ ] **E — Death Ray (`ViktorDeathRay` / `ViktorDeathRayMissile` / `ViktorEAugMissile`):** `70–250 + 0.7 AP`, drag-cast 550 start + 700 length, Aftershock 40% repeat / 100% fresh (`:203–332`). **Bugs:** `ViktorDeathRayMissile2` (`ExtraSpell4`, `:292`) is an empty stub; missile scripts read live `owner.Spells.E.Level` instead of cast rank (`:270`, `:316`); static `DeathRayHits`/`AftershockHits` are overwritten on recast and never cleaned up (`:34–35`).
- [ ] **R — Chaos Storm (`ViktorChaosStorm` / `ViktorChaosStormGuide`):** `150/250/350 + 0.55 AP` + 0.5s silence + 7s storm (`30/60/90 + 0.2 AP` DPS, +20% speed augmented) (`:345–404`, `:697–837`). **Bugs:** (1) `ViktorChaosStormTimer` (`:697–725`) lacks `PersistsThroughDeath = true`, so dying while R is active triggers `OnDeactivate` early, restoring R and subtracting the full `7s` from CD while leaving the storm running; (2) `pos` isn't clamped to `700` cast range (`:367`); (3) `Viktor_ChaosStorm_green.troy` (`:755`) is never stored/removed and has no enemy red variant; (4) `ActiveStorm` and `StormTargetPos` (`:36–37`) are never cleaned up on deactivate/disconnect.
- **Extras / Cross-Cutting:** 4 static mutable dictionaries (`DeathRayHits`, `AftershockHits`, `StormTargetPos`, `ActiveStorm` at `:34–37`) with zero cleanup. One stub comment (`ViktorDeathRayMissile2` at `:291`).
- **Pending To-Do:**
  - [ ] Verify/wire Hex Core starter item grant and per-augment upgrade buffs instead of hardcoding E/QE fallbacks (`ViktorSpells.cs:54–88`, `:842`).
  - [ ] Set `PersistsThroughDeath = true` on `ViktorChaosStormTimer` and compute elapsed duration (`now - startTime`) instead of subtracting a hardcoded `7f` (`:697–725`).
  - [ ] Store and remove emitters (and add enemy-team red variants) for `ViktorGravitonFieldZone` (`:587`) and `ViktorChaosStormAOE` (`:755`).
  - [ ] Clean up `DeathRayHits`, `AftershockHits`, `StormTargetPos`, `ActiveStorm` on storm end/disconnect (`:34–37`).
  - [ ] Clamp W (`:192`) and R (`:367`) target positions to `700` cast range, and trigger W's first slow/stack tick immediately (`:594`).
  - [ ] Snapshot E cast rank for missiles instead of reading live `owner.Spells.E.Level` (`:270`, `:316`).

---

### [ ] Vladimir (`Vladimir`)

- **Files:** 1 file, ~390 lines (`Characters/Vladimir/VladimirSpells.cs`)
- **Overview:** Core Q/W/E/R structure and Patch 4.20 numbers are present, **but two major bugs break his passive and ultimate**: R's 12% damage amp is completely dead (`OnTakeDamage`), and Crimson Pact double-subtracts previous-tick bonuses after `ResetToPermanent()`. Bonus HP calculation also uses linear pre-4.20 growth.
- **Status:** Has major gaps (2 critical bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `dbf47fba`.
  - Still open: W ignores spell shields: treated as a damage zone; E hits at once instead of with bolts; Lifesteal and spell vamp get no healing bonus from E.
  - Play-test: (1) Stack E four times, then Q: heals more; (2) R on a group: they take more damage, then it bursts after 5s; (3) W: cannot be targeted for 2s, then normal again.
  - Check in the game client: W pool visuals and lockout; E/R particles.
  - Audit claims below that testing or code reading disproved: W does not fire a 5th tick; R needs no 700 clamp: engine handles range; Hemoplague hitting minions is correct.
- [x] **Passive — Crimson Pact (`VladimirBloodGorged`):** **CRITICAL BUG (`VladimirSpells.cs:218–228`):** `Stats.ResetToPermanent()` (`AttackableUnit.cs:270`) already clears `_flatBonusTemp` before `OnUpdateStats()`, yet `VladimirBloodGorged` subtracts the *previous tick's* `grantedHp` and `grantedAp` anyway—causing AP/HP bonuses to oscillate and severely under-grant whenever Vladimir has both AP and bonus HP. **Bug (`:23–29`):** `GetBonusHealth` uses linear `542.8f + 85f * (lvl - 1)` instead of 4.20's non-linear growth (`Stats.cs:240`), undercounting bonus HP (~107 HP short at level 10).
- [x] **Q — Transfusion (`VladimirTransfusion`):** `90–230 + 0.60 AP` dmg, `15–55 + 0.25 AP` heal match 4.20 (`:49–78`). **Gaps:** Heals immediately on hit instead of via return missile (`VladimirTransfusionHeal` at `:80` is an empty stub); no `BreakSpellShields` or explicit `BaseTurret`/`ObjBuilding` guard in `TargetExecute`.
- [x] **W — Sanguine Pool (`VladimirSanguinePool`):** 20% current HP cost, 2s untargetable, 37.5% decaying MS burst, 40% slow, `80–300 + 15% bonus HP` dmg (`:86–109`, `:237–300`). **Bugs:** (1) Heals 15% of **pre-mitigation** `damagePerTick` (`:289`) instead of actual post-mitigation damage dealt; (2) inherits linear-growth `GetBonusHealth` bug (`:105`); (3) `OnDeactivate` (`:256–267`) unconditionally restores `SetCanAttack/Cast(true)`, `SetTargetable(true)`, `SetGhosted(false)` even under overlapping CC; (4) `ExecutePeriodically(0.5f, ref lastTick, true)` (`:281`) can fire a 5th tick at `t=2.0`.
- [x] **E — Tides of Blood (`VladimirTidesofBlood`):** Cost `30–70` HP (+25%/stack), dmg `60–160` (+25%/stack) `+ 0.45 AP`, radius 610, 4 stacks granting `+4–8%` healing/regen (`:112–151`, `:317–340`). **Gaps:** Instant AoE rather than homing missiles (`VladimirTidesofBloodNuke`/`Heal` are empty stubs); no explicit building/ward exclusion in `GetUnitsInArea`. Note: `OnHeal` modifier (`:335`) only runs *after* HP is added for `RGEN` heals (lifesteal/spellvamp) in `AttackableUnit.cs:605`.
- [x] **R — Hemoplague (`VladimirHemoplague`):** `150/250/350 + 0.70 AP` pop at 5s (`:165–192`, `:342–372`). **CRITICAL BUG (`:360`):** `VladimirHemoplagueDebuff` overrides **`OnTakeDamage`** to multiply `damageAmount *= 1.12f;`—**completely dead/no-op** because `OnTakeDamage` fires *after* HP is subtracted (`AttackableUnit.cs:797–799`)! Also `targetPos` isn't clamped to `700` cast range (`:173`), `VladimirHemoplagueMissile` (`:196`) is an empty stub, and `GetUnitsInArea` uses `VladimirKit.Enemies` (hits minions/monsters instead of champions only).
- **Extras / Cross-Cutting:** 4 empty ExtraSpell stubs (`VladimirBloodGorged`, `VladimirTransfusionHeal`, `VladimirTidesofBloodNuke`, `VladimirTidesofBloodHeal`, `VladimirHemoplagueMissile`).
- **Pending To-Do:**
  - [x] Fix `VladimirHemoplagueDebuff` to override `OnPreDamage` (or `OnPreMitigationDamage`) so the 12% damage amp actually applies (`VladimirSpells.cs:360`).
  - [x] Remove the stale `grantedHp`/`grantedAp` subtraction in `VladimirBloodGorged.OnUpdateStats` (since `ResetToPermanent` already cleared them) (`:218–228`).
  - [x] Fix `VladimirKit.GetBonusHealth` to use non-linear base HP from `owner.Stats.HealthPoints` instead of linear `542.8 + 85*(lvl-1)` (`:23–29`).
  - [x] Heal W based on post-mitigation damage dealt (`:289`) and guard W `OnDeactivate` against overlapping CC (`:256–267`).
  - [x] Clamp R `targetPos` to `700` range (`:173`) and confirm whether Hemoplague should affect enemy champions only (`:182`).

---

### [ ] Volibear (`Volibear`)

- **Files:** 1 file, ~627 lines (`Characters/Volibear/VolibearSpells.cs`)
- **Overview:** Patch 4.20 Q/W/E/R numbers and passive are wired, **but all three `OnHitUnit` hooks (Q, W passive, R) omit `damageSource == DAMAGE_SOURCE_ATTACK`**, letting spells/procs trigger Q fling, Frenzy AS stacks, and Thunder Claws lightning chains. Q chase detection also leaks stealthed enemies, and W uses linear HP growth.
- **Status:** Needs fixes (serious `OnHitUnit` bugs)
- **Progress (2026-12-25): On `main`, awaiting play-test.** Commits: `d314a531`, `3f5b94f3`.
  - Check in the game client: Q attack animation; W/R particles.
  - Audit claims below that testing or code reading disproved: Q/W/R OnHitUnit do not need a DAMAGE_SOURCE_ATTACK check: the engine only raises OnHitUnit for attack damage; VolibearQFling restoring CanMove etc. does not clobber other CC since the engine fix.
- [x] **Passive — Chosen of the Storm (`VolibearPassiveHeal` / `VolibearPassiveCD`):** 30% max HP over 6s below 30% HP, 120s CD (`:201–248`, `:547–590`). **Minor bug:** `OnTakeDamage` fires before `Stats.IsDead` is set (`AttackableUnit.cs:799` vs `:834`), so a one-shot lethal hit can waste the 120s passive CD.
- [x] **Q — Rolling Thunder (`VolibearQ`):** `+30–150` phys, 15% base / `30–50%` chase MS, 4s, flip, CD starts on deactivate (`:40–64`, `:250–411`). **Bugs:** (1) `OnHitUnit` (`:334`) does **not** check `damageSource == DAMAGE_SOURCE_ATTACK`—casting E or dealing item/proc damage consumes Q and flings from range; (2) `IsMovingTowardEnemyChampion()` (`:300–329`) doesn't check `IsVisibleByTeam` (reveals stealthed/bush enemies via MS boost) and triggers while standing still if facing an enemy; (3) `VolibearQFling.OnDeactivate` (`:396–401`) unconditionally restores `SetCanAttack/Cast/Move(true)` (clobbers overlapping CC); (4) `VolibearQAttack` (`:67–78`) is never hooked via `OverrideAutoAttack`.
- [x] **W — Frenzy (`VolibearW`):** `8–20%` AS × 3, active `80–260 + 15% bonus HP` (+1% per 1% missing HP) (`:83–124`, `:413–469`, `:606–626`). **Bugs:** (1) `CharScriptVolibear.OnHitUnit` (`:606`) does **not** check `damageSource == DAMAGE_SOURCE_ATTACK`—spells/procs grant Frenzy stacks; (2) `baseHealth` (`:110`) uses linear `HealthPerLevel * (champLevel - 1)` instead of 4.20 non-linear growth (`Stats.cs:240`), undercounting bonus HP (~108 HP short at level 10).
- [x] **E — Majestic Roar (`VolibearE`):** `60–240 + 0.6 AP`, `30–50%` slow 3s, fears non-champions 3s, radius 425 (`:128–167`). **Bug:** `if (unit is not Champion) ApplyFear(...)` (`:161`) can fear wards, pets, or epic monsters (Dragon/Baron) if returned by `Enemies`.
- [x] **R — Thunder Claws (`VolibearR`):** `75/115/155 + 0.3 AP` magic for 12s, chains to 4 total targets (`:171–196`, `:471–543`). **CRITICAL BUG (`:512`):** `VolibearR.OnHitUnit` does **not** check `damageSource == DAMAGE_SOURCE_ATTACK`—spells (E/W/Q proc) and item procs trigger full Thunder Claws chain lightning! Also lacks ward guard (`:517`, `:536`).
- **Pending To-Do:**
  - [x] Add `if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;` to `Buffs.VolibearQ.OnHitUnit` (`:334`), `Buffs.VolibearR.OnHitUnit` (`:512`), and `CharScriptVolibear.OnHitUnit` (`:606`).
  - [x] Fix `VolibearW` bonus HP calculation to use non-linear growth from `owner.Stats.HealthPoints` (`:110`).
  - [x] Check `unit.IsVisibleByTeam(voli.Team)` (and moving state) in `IsMovingTowardEnemyChampion` (`:300–329`).
  - [x] Guard `TryTriggerPassive` against lethal blow (`owner.Stats.CurrentHealth <= 0f`) (`:571`).
  - [x] Exclude wards/pets/epic monsters from `VolibearE` fear (`:161`) and guard `VolibearQFling.OnDeactivate` against overlapping CC (`:396`).

---

### [ ] Warwick (`Warwick`)

- **Files:** 1 file, ~565 lines (`Characters/Warwick/WarwickSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match `.ini` (including `Coefficient=1.67` on R and working 30% lifesteal via `SimplePercentStat`). Main bugs are `EternalThirst.OnHitUnit` missing `damageSource`/miss checks (plus manual call in R risking double-procs), Q healing pre-mitigation damage, R not triggering real item on-hits, and Blood Scent revealing stealthed champions.
- **Status:** Needs fixes
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Eternal Thirst (`Buffs.EternalThirst`):** `3–16` per stack × 3 stacks = `9–48` magic dmg + heal (`:260–322`). **CRITICAL BUG (`:297–304`):** `OnHitUnit` omits `damageSource == DAMAGE_SOURCE_ATTACK` and `hitResult is HIT_Dodge or HIT_Miss` guards—spells (Q), procs, and dodged/missed hits trigger Eternal Thirst! Also `Instances` static `Dictionary<uint, EternalThirst>` (`:264`) is unnecessary global mutable state, and `CharScriptWarwick.OnActivate` (`:555`) omits `APBonusDamageToTowers` and `ChampionChampionDelta`.
- [ ] **Q — Hungering Strike (`HungeringStrike`):** `max(75–275 + 1.0 AP, 8–16% max HP + 1.0 AP)` vs champions (flat only vs non-champions), 80% heal (`:15–48`). **Bug (`:46`):** Heals 80% of **pre-mitigation** `damage` instead of actual post-mitigation damage dealt! No `IsDead`/`BaseTurret`/`ObjBuilding` guard in `TargetExecute` (`:26`).
- [x] **W — Hunter's Call (`HuntersCall`):** `40–80%` self AS, half for allies in 1200 for 10s (`:51–87`). Solid.
- [ ] **E — Blood Scent (`BloodScent`):** Range `1500–4700`, MS `20–40%`, <50% HP (`:90–121`, `:365–493`). **Bugs:** (1) `ScanTargets` (`:397–417`) does **not** skip stealthed enemies (4.20 tooltip explicitly says "if they are not stealthed"); (2) `BloodScentSpeed` uses `REPLACE_EXISTING` every 0.5s (`:420`), respawning `wolfman_bloodscent_activate_speed.troy` twice per second instead of `RENEW_EXISTING`; (3) toggle CD `0.5s` matches `BloodScent.ini` (`Cooldown=0.5`), though tooltip says `4 sec`.
- [ ] **R — Infinite Duress (`InfiniteDuress`):** Blink, 1.8s suppress, 5 strikes totaling `250/335/420 + 1.67 bonus AD` (matches `InfiniteDuress.ini` `Coefficient=1.67`), 30% lifesteal (verified working via `SimplePercentStat.IncPercentBonus`) (`:124–244`). **Bugs:** (1) `ExecuteStrike` applies `DAMAGE_SOURCE_ATTACK` damage *and* explicitly calls `Buffs.EternalThirst.ApplyOnHit(owner, victim)` (`:225–231`), risking double-procs of Eternal Thirst if `ApplyDamage` dispatches `OnHitUnit`; (2) does **not** trigger real item/buff on-hit effects (BotRK, Wit's End, Red Buff, Sheen, etc.) despite tooltip; (3) `InfiniteDuressSuppression.OnDeactivate` (`:514–519`) unconditionally restores `SetCanAttack/Move/Cast(true)` (clobbers overlapping CC); (4) `InfiniteDuressChannel` (`:248`) is an empty stub.
- **Pending To-Do:**
  - [ ] Fix `GetGameTime()` (seconds) mixed with `ExecutePeriodically()` (milliseconds) in `BloodScent` scan at `WarwickSpells.cs:397` (`Functions.CS.cs:19-34`).
  - [ ] Add `damageSource != DamageSource.DAMAGE_SOURCE_ATTACK` and `HIT_Dodge`/`HIT_Miss` checks to `EternalThirst.OnHitUnit` (`:297`), and verify R doesn't double-proc Eternal Thirst (`:225–231`).
  - [ ] Heal Hungering Strike from post-mitigation damage dealt (`:46`) and add `IsDead`/building guards (`:26`).
  - [ ] Skip stealthed enemies in `BloodScent.ScanTargets` (`:410`) and switch `BloodScentSpeed` to `RENEW_EXISTING` (`:420`).
  - [ ] Support triggering item/buff on-hit effects on Infinite Duress strikes (`:225–231`) and guard `InfiniteDuressSuppression.OnDeactivate` (`:514`).
  - [ ] Add `APBonusDamageToTowers` and `ChampionChampionDelta` in `CharScriptWarwick.OnActivate` (`:555`) and remove static `EternalThirst.Instances` dictionary (`:264`).

---

### [ ] Wukong (`MonkeyKing`)

- **Files:** 1 file, ~580 lines (`MonkeyKing/MonkeyKingSpells.cs`)
- **Overview:** Patch 4.20 kit numbers match INI data (`MonkeyKingDoubleAttack`, `MonkeyKingDecoy`, `MonkeyKingNimbus`, `MonkeyKingSpinToWin`). Real bugs: **Q, E, and R all omit `CastingBreaksStealth = true` (Wukong stays invisible while casting them during W)**, Stone Skin acts as a stealth radar (no visibility check), E uses a timer with no dash-interruption check and lacks primary-target building/team guards, and R lacks `BreakSpellShields` and vertical knockup motion.
- **Status:** Needs fixes (1 major stealth bug)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `20156d39`, `a2773516`.
  - Still open: The decoy explodes when killed early; 4.20 behaviour unverified.
  - Play-test: (1) Use W at half health and look from the enemy side: the decoy must have the same health bar; (2) E on Sivir with her shield up: no damage.
  - Check in the game client: Nimbus Strike animation and clones; Cyclone knockup visual.
  - Audit claims below that testing or code reading disproved: CC flag clobbering (already fixed in engine).
- [x] **Passive — Stone Skin (`MonkeyKingPassive`):** `+4/6/8` Armor & MR per nearby enemy champ within `1400` at levels `1/7/13` (`MonkeyKingSpells.cs:278-289`) matches 4.20. Bug: `GetUnitsInArea` doesn't check visibility/stealth (`!GetStealthed`), so Stone Skin **counts invisible/unseen enemy champions** and acts as a stealth radar.
- [x] **Q — Crushing Blow (`MonkeyKingDoubleAttack`):** `+125` range, `+30/60/90/120/150 + 0.1 Total AD`, `10/15/20/25/30%` Armor shred for `3s`, CD `9/8/7/6/5`, mana `40` match INI. Bugs: **missing `CastingBreaksStealth = true`** (`MonkeyKingSpells.cs:72-76`, stays invisible in Decoy); Q CD starts on cast instead of on hit/expiry. (Bonus Q damage correctly hits structures while skipping shred, `MonkeyKingSpells.cs:326`.) ExtraSpell1/3 are unused stubs (`MonkeyKingSpells.cs:85-95`).
- [x] **W — Decoy (`MonkeyKingDecoy` / `MonkeyKingDecoyStealth` / `MonkeyKingDecoyClone`):** `1.5s` stealth, decoy explodes for `70/115/160/205/250 + 0.6 AP` in `325` AoE, CD `18/16/14/12/10`, mana `50/55/60/65/70` match INI. Bug: `MonkeyKingDecoyStealth.OnSpellCast` (`MonkeyKingSpells.cs:385-391`) relies on `spellVars.CastingBreaksStealth`, which **Q, E, and R all fail to set** — allowing Wukong to Q/E/R while stealthed. ExtraSpell2 (`MonkeyKingDecoySwipe`, `MonkeyKingSpells.cs:145`) is an unused stub.
- [x] **E — Nimbus Strike (`MonkeyKingNimbus`):** `60/105/150/195/240 + 0.8 bonus AD` to up to `3` targets, `+30/35/40/45/50%` AS for `4s`, CD `8s`, mana `45/50/55/60/65`, range `650` match 4.20 (`MonkeyKingNimbus.ini` has stale `Coefficient=0.5`). Bugs: **missing `CastingBreaksStealth = true`** (`MonkeyKingSpells.cs:158-163`); **uses `CreateTimer(travelTime, ...)` (`MonkeyKingSpells.cs:195-213`)** to static `target.Position` with no homing or dash-interrupt check (still deals AoE damage and grants AS if stunned mid-dash); primary target lacks `IsBuilding` and `target.Team == owner.Team` guards (`MonkeyKingSpells.cs:167-171`). Extra stubs: `MonkeyKingNimbusKick`/`Clone` (`MonkeyKingSpells.cs:216-225`).
- [x] **R — Cyclone (`MonkeyKingSpinToWin` / `MonkeyKingSpinToWinLeave`):** `20/110/200 + 1.1 Total AD` physical DPS over `4s`, `1s` knockup once per target, ramping `+5..+20%` MS, recastable to cancel, CD `120/105/90`, mana `100` match INI. Bugs: **missing `CastingBreaksStealth = true`** (`MonkeyKingSpells.cs:231-236`); missing `BreakSpellShields(unit)` (`MonkeyKingSpells.cs:510`); `MonkeyKingSpinToWinKnockup` (`MonkeyKingSpells.cs:526-535`) has no vertical knockup motion and unconditionally sets `SetCanMove/Cast/Attack(true)` on deactivate; `MonkeyKingSpinToWin.OnDeactivate` (`MonkeyKingSpells.cs:478`) unconditionally sets `SetCanAttack(owner, true)`; Q/E/W are not sealed during Cyclone.
- **Extras / Cross-Cutting:** Static `MonkeyKingKit.States` (`MonkeyKingSpells.cs:30`) leaks across disconnects/games. No `TODO`/`FIXME` comments.
- **Pending To-Do:**
  - [x] Set `CastingBreaksStealth = true` on `MonkeyKingDoubleAttack` (`MonkeyKingSpells.cs:72`), `MonkeyKingNimbus` (`MonkeyKingSpells.cs:158`), and `MonkeyKingSpinToWin` (`MonkeyKingSpells.cs:231`).
  - [x] Filter `MonkeyKingPassive` (`MonkeyKingSpells.cs:278`) to visible (non-stealthed) enemy champions only.
  - [x] Make `MonkeyKingNimbus` (`MonkeyKingSpells.cs:195-213`) home/cancel on interrupt and guard primary target against buildings/allies.
  - [ ] Add `BreakSpellShields` and knockup motion to `MonkeyKingSpinToWin`, stop unconditional CC/attack resets (`MonkeyKingSpells.cs:478,510,526-535`), and seal Q/W/E while spinning.
  - [ ] Clear `MonkeyKingKit.States` on disconnect/reset.

---

### [ ] Xerath (`Xerath`)

- **Files:** 1 file, ~609 lines (`Characters/Xerath/XerathSpells.cs`)
- **Overview:** Patch 4.2 rework kit is structurally complete, **but has several major interactive bugs**: Q cannot be re-aimed while charging and still fires if interrupted by CC, E is a cast-time hitscan fake missile, W may have a 1s CD bug from INI `Cooldown1=1`, and R recasting charges 100 mana per shot and cannot be cancelled by moving.
- **Status:** Has major gaps (several gameplay-breaking bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `0eca2dcb`, `e568400e`, `062babfe`.
  - Still open: Q release and R aiming need a real client.
  - Play-test: (1) Hold Q, release: the beam goes where you aim at release; (2) R: fire 3 shots, or cancel with a move order (30s cooldown if no shot was fired); (3) E stuns the first enemy it touches.
  - Check in the game client: Q hold/release with a real client; R pulse targeting after slot swap, channel bar, move cancel; E orb visual.
  - Audit claims below that testing or code reading disproved: W 1s cooldown was real; E also used Cooldown (18..10) instead of recharge 13..11; R was worse than described: nothing happened until the 10s channel ended.
- [x] **Passive — Mana Surge (`XerathAscended2`):** 12s CD, doubled vs champions (`:353–392`). **Bugs:** Uses linear `30 + (lvl-1)*10` capped at 195 instead of Riot's curved table (e.g., level 6 gives 80 instead of 54); `OnHitUnit` (`:366`) omits `HIT_Dodge`/`HIT_Miss` and ward checks.
- [x] **Q — Arcanopulse (`XerathArcanopulseChargeUp`):** `80–240 + 0.75 AP`, 750->1400 range over 1.5s, 3s max hold w/ 50% mana refund, up to 50% self-slow (`:21–125`, `:394–427`). **CRITICAL BUGS:** (1) `ChannelingCancelStop` (`:56–64`) fires the beam **even when interrupted by CC** (should cancel + refund 50% mana); (2) fires at `GetCastSpellTargetPos(spell)` from *charge start*, ignoring release aim (`XerathArcanopulse2` `:136` never forwards its target pos); (3) `XerathQCharge` (`:402–425`) disables attacks but does **not** lock W/E/R (`SetCanCast(false)`).
- [x] **W — Eye of Destruction (`XerathArcaneBarrage2`):** `60–180 + 0.6 AP` (+50% center), 10% outer / `60–80%` decaying center slow, 1000 range (`:145–210`, `:429–461`). **Bug:** `XerathArcaneBarrage2.ini` has `Cooldown1..5=1` with `AmmoRechargeTime=14` and `MaxAmmo=1`, and the script never calls `SetSlotSpellCooldownTimeVer2`—verify/fix cooldown (risks 1s W cooldown!). Also `0.5s` delay (`:181`) vs real 4.20 `0.625–0.75s`.
- [x] **E — Shocking Orb (`XerathMageSpear`):** `80–200 + 0.45 AP`, `0.75–2.0s` distance-scaled stun, 1050 range (`:213–287`). **MAJOR BUG:** Implemented as cast-time **hitscan** + `CreateTimer`—enemies who walk into the orb after cast are never hit, and enemies who Flash/dash out still get hit and stunned! `XerathMageSpearMissile` (`ExtraSpell6`, `:292`) is an empty stub.
- [x] **R — Rite of the Arcane (`XerathLocusOfPower2`):** 10s root, 3 shots, `190/245/300 + 0.43 AP`, `3200/4400/5600` range, 50% CD refund if 0 shots fired (`:296–342`, `:463–589`). **CRITICAL BUGS:** (1) Never swaps slot 3 to `XerathLocusPulse` (`ManaCost=0`), so recasting `XerathLocusOfPower2` charges **100 mana per shot**; (2) no move-command cancel handler (tooltip: "deactivated by issuing a move command"); (3) `SetSlotSpellCooldownTimeVer2(0.6f, ...)` (`:316`) runs in `SelfExecute` and risks being overwritten by engine post-cast CD; (4) `OnDeactivate` (`:526–527`) unconditionally restores `SetCanMove/Attack(true)` (clobbers overlapping CC); (5) static `Active` dictionary (`:465`).
- **Extras / Cross-Cutting:** `CharScriptXerath.OnDisconnect` (`:604`) casts inventory slot 6 (legacy copy-paste snippet).
- **Pending To-Do:**
  - [x] Fix Q `ChannelingCancelStop` to distinguish player release vs CC interrupt (refund 50% mana on CC), forward release target position from `XerathArcanopulse2`, and lock other spells while charging (`XerathSpells.cs:56–64`, `:136`, `:402`).
  - [x] Replace E hitscan+timer with a real `XerathMageSpearMissile` projectile (`:213–293`).
  - [x] Swap R slot 3 to `XerathLocusPulse` (0 mana) while active and add move-order cancel support (`:296–342`, `:463–589`).
  - [x] Verify/enforce W's `14/13/12/11/10s` cooldown instead of INI `Cooldown1=1` (`:145–210`).
  - [x] Use Riot's curved 30..195 Mana Surge table and add `HIT_Dodge`/`HIT_Miss` checks (`:366–380`).
  - [x] Remove static `XerathLocusOfPower2.Active` leak on disconnect (`:465`) and guard `OnDeactivate` CC flags (`:526`).

---

### [ ] Xin Zhao (`XinZhao`)

- **Files:** 1 file, ~462 lines (`Characters/XinZhao/XinZhaoSpells.cs`)
- **Overview:** Clean, complete Patch 4.20 kit with accurate damage, ratios, CDR reduction on Q, 3rd-hit heal on W, Challenge mechanic, and R knockback/resist scaling. Only minor edge-case bugs (static state cleanup, E dash/impact desync, unconditional `SetStunned(false)`, ward guards, and empty Thrust stubs).
- **Status:** Solid baseline (minor fixes needed)
- **Progress (2026-12-25): Not started.**
- [ ] **Passive — Challenge (`XenZhaoPuncture`):** `-15%` Armor for 3s, single target at a time, guarded against buildings (`:42–57`, `:249–263`). Minor: hitting a ward can move Challenge off a champion (missing ward guard).
- [ ] **Q — Three Talon Strike (`XenZhaoComboTarget`):** AA reset, 3 hits of `+15–75 + 20% Total AD` phys, `-1s` W/E/R CD per hit, 3rd hit 0.75s knockup (`:67–86`, `:422–458`). **Minor gaps:** `XenZhaoKnockup` (`:290–310`) moves unit to its current pos (no vertical displacement if dist=0) and unconditionally calls `SetStunned(false)` on deactivate; Q CD starts on activation instead of after 3rd hit/expiry; `XenZhaoThrust/2/3` (`:85–95`) are empty stubs.
- [x] **W — Battle Cry (`XenZhaoBattleCry`):** Passive heals `26–50 + 0.70 AP` every 3rd AA; active `+40–80%` AS for 5s (`:103–119`, `:405–419`). Minor: `WPassiveCount` increments on wards.
- [ ] **E — Audacious Charge (`XenZhaoSweep`):** `70–210 + 0.60 AP` magic AoE, `25–45%` slow 2s, applies Challenge (`:122–182`). **Minor bugs:** `DashToLocation` targets cast-time `dest` (`:149`), while impact timer reads `target`'s live position (desyncs if target Flashes/dashes); `AoERadius = 250f` vs `CastRadius=210` in INI; missing explicit building/ward guards in `GetUnitsInArea`.
- [ ] **R — Crescent Sweep (`XenZhaoParry`):** `75/175/275 + 1.0 bonus AD + 15% current HP` phys (max 600 vs non-champions), knocks back non-challenged, `+15/20/25` Armor & MR per champ hit for 6s (`:185–244`). **Minor bugs:** `MoveAway` knockback distance `450f` (`:227`) vs ~600 in 4.20; `XenZhaoParryStun.OnDeactivate` (`:356`) unconditionally calls `SetStunned(false)`; no explicit building/ward guard in `GetUnitsInArea`.
- **Extras / Cross-Cutting:** `XinZhaoKit.States` (`:30`) is a static `Dictionary<uint, State>` never cleaned up on disconnect/game end.
- **Pending To-Do:**
  - [ ] Clean up `XinZhaoKit.States` on disconnect/cleanup (`XinZhaoSpells.cs:30`).
  - [ ] Guard `ApplyChallenge` / `WPassiveCount` against wards (`:42`, `:412`).
  - [ ] Sync E impact AoE position with Xin Zhao's dash landing (`:149–162`) and consider starting Q cooldown after 3rd hit/expiry (`:67`).
  - [ ] Guard `XenZhaoKnockup` (`:305`) and `XenZhaoParryStun` (`:356`) `OnDeactivate` against overlapping CC.

---

### [ ] Yasuo (`Yasuo`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `157` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Yasuo/Spells/` · 0 `ExtraSpells` · 53 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch. 53 unlisted spell INIs (Flow shield, Steel Tempest 3-stage tornado, Wind Wall projectile blocker, Sweeping Blade per-target CD, Last Breath knockup detection).
- [ ] **Passive — Way of the Wanderer (`YasuoPassive`):** Not implemented. Yasuo's Critical Strike Chance is doubled. Additionally, Yasuo builds toward a shield whenever he is moving. The shield triggers when he takes damage from a champion or monster.
- [ ] **Q — Steel Tempest (`YasuoQW`):** Not implemented (CD `6/5.5/5/4.5/4`, Cost `0/0/0/0/0`, Range `3250`).
- [ ] **W — Wind Wall (`YasuoWMovingWall`):** Not implemented (CD `26/24/22/20/18`, Range `6000`).
- [ ] **E — Sweeping Blade (`YasuoDashWrapper`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `475`).
- [ ] **R — Last Breath (`YasuoRKnockUpComboW`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `1200`).
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Yasuo/Spells/`.
  - [ ] Implement `CharScriptYasuo` + Passive (`Way of the Wanderer`).
  - [ ] Implement Q (`YasuoQW`), W (`YasuoWMovingWall`), E (`YasuoDashWrapper`), and R (`YasuoRKnockUpComboW`).
  - [ ] Test headless + in-game, then remove `"Yasuo"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Yorick (`Yorick`)

- **Files:** 1 file, ~659 lines (`Characters/Yorick/YorickSpells.cs`)
- **Overview:** Full Patch 4.20 pre-rework kit with all 3 ghouls, Unholy Covenant tracking, and Omen of Death clone+reanimation. Key bugs are pre-mitigation healing on E and Ravenous Ghoul, Yorick R triggering before shields are consumed, missing team/ward/miss guards, and all 4 ExtraSpell summon/revive stubs.
- **Status:** Needs fixes
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 6).** Reviewed. Commits: `b3851deb`, `4c429ffc`.
  - Still open: If Yorick dies before the marked ally does, the revive ends; not verified against 4.20.
  - Play-test: (1) Hit an enemy with W: strong slow first, then a weaker one near the ghoul; (2) R an ally who then dies: check who gets the kill when the 10 seconds end.
  - Check in the game client: R revive visuals and reanimated state; Ghoul models, movement and aggro.
  - Audit claims below that testing or code reading disproved: W 600 range is right: YorickDecayed.ini CastRange1=600; R already cannot target enemies (spell flags); Ghoul base HP (60) can never exceed 35% of Yorick's HP; Revenant damage scaling is intended: all its damage is reduced.
- [x] **Passive — Unholy Covenant (`YorickUnholySymbiosis`):** `+5%` AA dmg (`OnPreDealDamage`) and `-5%` dmg taken (`OnPreDamage`) per active summon, ghouls get 35% AD & HP (`:202–254`, `:376–380`). **Bugs:** Ghoul stats snapshot at spawn only (and won't shrink below base minion HP if `base > 35%` Yorick HP); static `ActiveSummons` (`:205`) is reset on `OnActivate` but never removed on disconnect.
- [x] **Q — Omen of War (`YorickSpectral`):** `+30–150 + 0.2 Total AD` (1.2 Total AD total), ghoul `+8–40` dmg, `+15–35%` MS, 5s ghoul (`:15–38`, `:256–312`). **Bugs:** `YorickSpectralEmpower.OnHitUnit` (`:279`) omits `HIT_Dodge`/`HIT_Miss` checks; `YorickSummonSpectral` (`:194`) is an empty stub; ghouls use generic `Minion.lua`.
- [x] **W — Omen of Pestilence (`YorickDecayed`):** `60–200 + 1.0 AP` AoE, `20–40%` burst slow (1.5s), `10–20%` aura slow (`:41–95`). **Bugs:** Clamps `targetPos` to `600f` (`:65`) vs `CastRange=550` in `YorickDecayed.ini`; `YorickSummonDecayed` (`:192`) is an empty stub; lacks building/ward guards in `GetUnitsInArea`.
- [x] **E — Omen of Famine (`YorickRavenous`):** `55–175 + 1.0 bonus AD` magic dmg, 40% heal, Ravenous Ghoul lifesteal (`:98–151`, `:435–445`). **Bugs:** (1) Both E cast heal (`damage * healRatio`, `:131`) and Ravenous Ghoul `OnHitUnit` heal (`:440`) use **pre-mitigation** damage instead of actual post-mitigation damage dealt; (2) ghoul `OnHitUnit` omits `HIT_Dodge`/`HIT_Miss` and building/ward guards; (3) `YorickSummonRavenous` (`:193`) is an empty stub.
- [x] **R — Omen of Death (`YorickReviveAlly`):** Clone deals `45/60/75%` ally AD for 10s, sacrifices to reanimate ally for 10s (`:154–189`, `:487–621`). **CRITICAL BUG (`:571`):** `YorickReviveAllyMark.OnPreDamage` runs *before* `ConsumeShields` (`AttackableUnit.cs:784` vs `:795`), so lethal damage absorbed by a shield falsely sacrifices the revenant and kills/reanimates the ally! **Bugs:** `TargetExecute` (`:166`) omits `ally.Team == owner.Team` check; `YorickRevenantBrain.OnPreDealDamage` (`:520`) scales *all* damage by `adRatio`; no Alt+RMB/recast pet control script; `YorickRARevive` (`:195`) is an empty stub.
- **Extras / Cross-Cutting:** `CharScriptYorick.OnDisconnect` (`:654`) casts inventory slot 6 (legacy copy-paste snippet).
- **Pending To-Do:**
  - [x] Fix Yorick R trigger to account for shields (don't sacrifice revenant when shield absorbs lethal hit) (`YorickSpells.cs:571`).
  - [x] Heal Yorick E (`:131`) and Ravenous Ghoul (`:440`) from post-mitigation damage dealt; add `HIT_Dodge`/`HIT_Miss` checks on Q (`:279`) and ghoul (`:435`).
  - [x] Verify `ally.Team == owner.Team` in `YorickReviveAlly.TargetExecute` (`:166`).
  - [x] Fix W clamp from `600f` to `550f` (`:65`).
  - [x] Remove `ActiveSummons[owner.NetId]` on disconnect (`:205`) and make ghoul stats scale properly when base minion HP > 35% Yorick HP (`:376`).

---

### [ ] Zac (`Zac`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `154` · Spell INIs in `Server/Content/GameClient/DATA/Characters/Zac/Spells/` · 1 `ExtraSpells` · 7 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Cell Division (`ZacPassiveChunkDrop`):** Not implemented. Each time Zac hits an enemy with an ability, he sheds a chunk of himself that can be reabsorbed to restore Health. Upon taking fatal damage, Zac splits into 4 bloblets that attempt to recombine. If any bloblets remain...
- [ ] **Q — Stretching Strike (`ZacQ`):** Not implemented (CD `9/8.5/8/7.5/7`, Cost `0/0/0/0/0`, Range `2500`).
- [ ] **W — Unstable Matter (`ZacW`):** Not implemented (CD `5/5/5/5/5`, Cost `0/0/0/0/0`, Range `350`).
- [ ] **E — Elastic Slingshot (`ZacE`):** Not implemented (CD `24/21/18/15/12`, Cost `0/0/0/0/0`, Range `300`).
- [ ] **R — Let's Bounce! (`ZacR`):** Not implemented (CD `0`, Cost `0/0/0/0/0`, Range `519.6`).
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `ZacETimingMissile`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Characters/Zac/Spells/`.
  - [ ] Implement `CharScriptZac` + Passive (`Cell Division`).
  - [ ] Implement Q (`ZacQ`), W (`ZacW`), E (`ZacE`), and R (`ZacR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Zac"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Zed (`Zed`)

- **Files:** 1 file, ~739 lines (`Characters/Zed/ZedSpells.cs`)
- **Overview:** Very clean Patch 4.20 kit with W/R shadow swapping, Q/E mimicry, energy refund, W cooldown trim, and passive bonus AD (verified working). **Two major damage bugs exist:** Q omits the 60% passthrough damage reduction, and Death Mark accumulates *post-mitigation, post-shield* damage instead of pre-mitigation damage (plus pops even if cleansed).
- **Status:** Needs fixes (2 major damage bugs)
- **Progress (2026-12-25): On `sandbox`, awaiting play-test (batch 2).** Reviewed. Commits: `05213fcc`, `fa265562`.
  - Still open: The Death Mark burst is not blocked by a shield raised after the mark; Dash length of R (0.4s) not verified.
  - Play-test: (1) W then Q and E: the shadow copies both; (2) R, deal damage, wait 3s: the mark bursts; (3) R at level 6 with one ability not learned: it stays locked.
  - Check in the game client: own and shadow shuriken visuals and aim; Death Mark pop.
  - Audit claims below that testing or code reading disproved: cooldown fallbacks ignoring CDR never run: the slot is already on cooldown when read; missed by audit: Zed himself threw no shuriken at all.
- [x] **Passive — Contempt for the Weak (`CharScriptZed.OnHitUnit`):** `6/8/10%` max HP magic below 50% HP, 10s per-target CD matches 4.20 (`:669–712`). Minor: guards `BaseTurret` but not `ObjBuilding` or wards.
- [x] **Q — Razor Shuriken (`ZedShuriken` / `MisOne` / `MisTwo`):** `75–235 + 1.0 bonus AD`, secondary shuriken 50% on same target, energy refund (`:12–52`, `:387–419`). **CRITICAL BUG (`:399`):** Completely missing **60% passthrough damage reduction** for enemies hit after the first target (`Effect2Amount` = `45/69/93/117/141` and `Coefficient2 = 0.6` are unused)! Also `ShurikenHit` (`:387`) lacks `IsDead`/`BaseTurret`/`ObjBuilding` guards.
- [x] **W — Living Shadow (`ZedShadowDash` / `ZedW2`):** 4s shadow, swap, `+5–25%` bonus AD passive (verified working via `ADStat.IncPercentBonus`), energy refund (`:93–147`, `:265–336`, `:506–531`). **Bug (`:108`):** Fallback `data.Cooldown[rank]` ignores CDR (`GetPercentCooldownMod`) if `owner.Spells.W.CurrentCooldown` is `0` during `SelfExecute`. Also fallback timer (`:119`) spawns at unclamped `dest` if missile never ends.
- [x] **E — Shadow Slash (`ZedPBAOEDummy` / `ZedPBAOE`):** `60–180 + 0.8 bonus AD`, 2s W trim per champ hit by Zed, mimicked slow `20–40%` (or `30–60%` double hit), no double damage (`:55–90`, `:421–468`). Solid; minor: `Slash` skips `BaseTurret` but not `ObjBuilding`/wards.
- [x] **R — Death Mark (`ZedUlt` / `ZedR2`):** Dash behind target, 6s shadow, swap, 3s mark pop = `1.0 Total AD + 20/35/50%` dmg dealt (`:150–231`, `:579–664`). **CRITICAL BUGS:** (1) `ZedUltExecute.OnTakeDamage` (`:598`) claims in a comment to receive pre-mitigation damage, **which is false**—`AttackableUnit.cs:799` fires `OnTakeDamage` *after* armor/MR mitigation, bot handicap, and shields! Must use `OnPreMitigationDamage`; (2) `OnDeactivate` (`:612`) pops Death Mark even when `expired == false` (e.g., QSS/cleanse); (3) `readyAt` fallback (`:167`) ignores CDR if `R.CurrentCooldown` is `0` during `TargetExecute`; (4) `ZedUltDash` (`:191`) lasts `0.4s` vs `0.75s` in 4.20; (5) `TargetExecute` (`:159`) lacks `IsDead`/`Champion` checks.
- **Extras / Cross-Cutting:** 5 static mutable dictionaries in `ZedState` (`W`, `R`, `ArmedW`, `Volleys`, `Slashes`) are never cleaned up on disconnect/game end.
- **Pending To-Do:**
  - [x] Switch `ZedUltExecute` from `OnTakeDamage` to `OnPreMitigationDamage` so Death Mark records pre-mitigation damage (`ZedSpells.cs:598`).
  - [x] Gate `ZedUltExecute.OnDeactivate` pop on `if (!expired || IsDead(owner)) return;` so cleanses prevent detonation (`:612`).
  - [x] Implement per-missile first-target tracking in `ZedState.ShurikenHit` for 60% passthrough damage (`Effect2Amount`/`Coefficient2`) (`:387–405`).
  - [x] Multiply fallback cooldowns by `(1f + GetPercentCooldownMod(owner))` in `ZedShadowDash` (`:108`) and `ZedUlt` (`:167`).
  - [ ] Extend `BaseTurret` guards to `ObjBuilding`/wards across passive/Q/E/R, clamp W fallback spawn (`:119`), and clean up `ZedState` dictionaries on disconnect.

---

### [ ] Ziggs (`Ziggs`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `115` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 7 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Short Fuse (`ZiggsPassiveBuff`):** Not implemented. Every 12 seconds, Ziggs' next basic attack deals bonus magic damage. This cooldown is reduced whenever Ziggs uses an ability.
- [ ] **Q — Bouncing Bomb (`ZiggsQ`):** Not implemented.
- [ ] **W — Satchel Charge (`ZiggsW`):** Not implemented.
- [ ] **E — Hexplosive Minefield (`ZiggsE`):** Not implemented.
- [ ] **R — Mega Inferno Bomb (`ZiggsR`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `ZiggsRBoom`, `ZiggsPassiveAttack`, `ZiggsE2`, `ZiggsE3`, `ZiggsQSpell`, `ZiggsQSpell2`, `ZiggsQSpell3`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptZiggs` + Passive (`Short Fuse`).
  - [ ] Implement Q (`ZiggsQ`), W (`ZiggsW`), E (`ZiggsE`), and R (`ZiggsR`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Ziggs"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---

### [ ] Zilean (`Zilean`)

- **Files:** 1 file, ~422 lines (`Characters/Zilean/ZileanSpells.cs`)
- **Overview:** Very clean, faithful Patch 4.20 pre-rework Zilean kit with all numbers matching `.ini` files. Only a few real edge-case bugs: R triggers *before* shields absorb lethal damage, Q double-bomb edge cases (enemy Zilean mirror match / target dies before second bomb attach), missing enemy/ally/champion guards on R, and unconditional CC flag resets on R stasis end.
- **Status:** Solid baseline (minor/R-shield fix needed)
- **Progress (2026-12-25): Not started.**
- [x] **Passive — Heightened Learning (`HeightenedLearning`):** `+8%` XP to self and allies within 1500 (`:165–210`). Matches 4.20!
- [ ] **Q — Time Bomb (`TimeBomb`):** `90/145/200/260/320 + 0.9 AP`, 4s fuse, 330 radius, double-bomb detonates existing (`:15–58`, `:212–265`). **Minor bugs:** (1) `SpellBuffRemove(target, nameof(Buffs.TimeBombBuff), owner)` (`:51`) passes `attacker = owner`, so it won't detonate an enemy Zilean's bomb in a mirror match; (2) if the first bomb's detonation kills `target`, `:54` still calls `AddBuff` on the now-dead target; (3) missing the 3-2-1 true damage ticks (which drew turret aggro immediately in 4.20); (4) `TimeBombBuff` lacks `BaseTurret`/`ObjBuilding` guards.
- [x] **W — Rewind (`Rewind`):** Reduces Q/E/R CD by 10s, CD `18/15/12/9/6`, mana `50` (`:61–94`). Matches 4.20!
- [x] **E — Time Warp (`TimeWarp`):** `55%` haste/slow for `2.5/3.25/4/4.75/5.5s`, CD `20`, mana `80`, range `700` (`:97–133`). Matches 4.20! Minor: relies on INI flags for champion targeting.
- [ ] **R — Chronoshift (`ChronoShift`):** `600/850/1100 + 2.0 AP` revive HP, 7s mark, 2s stasis, CD `180`, mana `125/150/175`, range `900` (`:136–159`, `:319–402`). **Bugs:** (1) **Shield bug (`:340`):** `ChronoShiftMark.OnPreDamage` runs *before* `ConsumeShields` (`AttackableUnit.cs:784` vs `:795`), so lethal damage that a shield would absorb falsely triggers Chronoshift! (2) `TargetExecute` (`:146`) omits `target.Team == owner.Team && target is Champion` guard; (3) `ChronoReviveStasis.OnDeactivate` (`:381–385`) unconditionally restores `SetTargetable/CanMove/CanAttack/CanCast(true)` (clobbers overlapping CC).
- **Extras / Cross-Cutting:** `CharScriptZilean.OnDisconnect` (`:417`) casts inventory slot 6 (legacy copy-paste snippet).
- **Pending To-Do:**
  - [ ] Prevent `ChronoShiftMark.OnPreDamage` from triggering when active shields absorb the lethal hit (`ZileanSpells.cs:340`).
  - [ ] Add `target.Team == owner.Team && target is Champion` guard in `ChronoShift.TargetExecute` (`:146`).
  - [ ] Check `if (IsDead(target)) return;` after detonating an existing bomb in `TimeBomb.TargetExecute` (`:51–54`), and handle mirror-match attacker removal.
  - [ ] Consider adding the 3-2-1 countdown tick (turret aggro on cast) to `TimeBombBuff` (`:212–265`).

---

### [ ] Zyra (`Zyra`)

- **Files:** 0 files (no folder in `Chronobreak-Scripts` or `CBProject-Converted`; **disabled in Launcher**)
- **Status:** Unimplemented (Group 8)
- **Progress (2026-12-25): Out of scope (disabled).**
- **Data available:** Champion ID `143` · Spell INIs in `Server/Content/GameClient/DATA/Spells/` · 3 `ExtraSpells` · 0 unlisted spell INIs
- **Overview:** Not implemented at all on the server and currently disabled in `Launcher/ChampionCatalog.cs`. Requires full Patch 4.20 `CharScript` + Q/W/E/R + `ExtraSpells` implementation from scratch.
- [ ] **Passive — Rise of the Thorns (`ZyraPassiveDeathDisplay`):** Not implemented. When Zyra dies, she briefly returns to her plant form. After 2 seconds, she can press any ability to fire a thorn toward her cursor, dealing true damage to each enemy it strikes.
- [ ] **Q — Deadly Bloom (`ZyraQFissure`):** Not implemented.
- [ ] **W — Rampant Growth (`ZyraSeed`):** Not implemented.
- [ ] **E — Grasping Roots (`ZyraGraspingRoots`):** Not implemented.
- [ ] **R — Stranglethorns (`ZyraBrambleZone`):** Not implemented.
- **Extras / Cross-Cutting:** `ExtraSpells` in `.ini`: `ZyraBrambleZoneSplash`, `ZyraGraspingRoots`, `ZyraPassiveDeathMissile`.
- **Pending To-Do:**
  - [ ] Verify Patch 4.20 spell `.ini` values & `.troy` particle names in `Server/Content/GameClient/DATA/Spells/`.
  - [ ] Implement `CharScriptZyra` + Passive (`Rise of the Thorns`).
  - [ ] Implement Q (`ZyraQFissure`), W (`ZyraSeed`), E (`ZyraGraspingRoots`), and R (`ZyraBrambleZone`).
  - [ ] Implement all gameplay-relevant `ExtraSpells`, projectiles, pets, and alternate forms.
  - [ ] Test headless + in-game, then remove `"Zyra"` from `DisabledChampions` in `Launcher/ChampionCatalog.cs`.

---
