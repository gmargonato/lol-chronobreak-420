# Champion Implementation Roadmap (Patch 4.20)

Working execution plan and progress tracker for bringing all **122 playable champions** to upper-tier Patch 4.20 quality.

**Two-file layout under `Docs/`:**
- **`Docs/CHAMPIONS_ROADMAP.md` (this file):** the ordered execution plan — *what to fix next and in what order*.
- **[CHAMPIONS_PLAN.md](CHAMPIONS_PLAN.md):** the per-champion reference & cold-audit checklist — *exact file paths, line numbers, ability status (`[x]`/`[ ]`), and detailed bug notes for all 122 champions*.

Updated 2026-12-25. **The batches, test results, play-test list and decisions for you are in [CHAMPIONS_PLAN.md](CHAMPIONS_PLAN.md#where-we-are-2026-12-25).** Phase 0 and the champions marked "On sandbox" are on `sandbox`. The rest is not on `sandbox` or `main` yet.

**Boxes here:** a Phase 0 item is `[x]` when it is written and tested. A champion stays `[ ]` until its fix is on `sandbox` or `main` and checked in the game client; the text in italics shows its progress.

## Recent Fixes Already on `main`

- **`54529bab`** — Fixed character `.ini` filename case lookup in `ContentManager.cs` (`FindCharacterFile` now reads actual casing from disk, fixing `DravenBasicAttack` and any other champion affected by lowercase script lookup). Also removed Draven's old bot-only auto-catch mode from `DravenSpinning.cs`.
- **`172471eb`** — Confirmed `OlafAxeRecall` in-game and removed temporary `OLAF_RECALL` test switches (`OlafSpells.cs`) and `Aatrox` leap tracing (`TraceQ`).

> [!NOTE] **Worktree & commit rules**
> - Follow `AGENTS.md`: work in `Game-Sandbox` (`sandbox` branch); these two documents live on `main`.
> - Headless matches verify math, cooldowns, stacks and crashes, never player key presses, recasts, HUD counters or visuals.

---

## Execution Order Overview

| Phase | Scope | Count | Primary Goal |
| --- | --- | ---: | --- |
| **Phase 0** | `Server/GameServerLib` | 10 engine fixes | Eliminate shared bugs once before editing champion scripts |
| **Phase 1** | P0 broken gameplay | 16 champions | Fix unplayable, huge-math, and stuck-state bugs first |
| **Phase 2** | High-impact bugs & VFX | 19 champions | Finish Phase 0 fallout + major missing VFX/recasts/mechanics |
| **Phase 3** | Remaining `Needs fixes` | 44 champions | Work through 5 thematic batches (3A–3E) |
| **Phase 4** | `Solid baseline` polish | 22 champions | Close minor guards, static leaks, and verify 4.20 parity |
| **Phase 5** | Group 8 unimplemented | 21 champions | Build from scratch (simple → multi-form/custom physics) |
| **Total** | | **122 / 122** | Every champion assigned exactly once (0 duplicates, 0 omissions) |

---

## Open Decisions Before Starting

- [x] **Phase 0.2 (buff-scoped `SetStatus`), done in the engine:** Confirm fixing `Buff.cs` + `Functions.StatusFlags.cs` directly in `GameServerLib` (fixes ~45+ champions in one change) instead of rewriting each champion script.
- [ ] **Teemo R (`TryBounce`):** Remove Patch 5.15 mushroom bouncing for strict 4.20 parity *(default)*, or keep it.
- [ ] **Tryndamere R (`minHp`):** Override `.ini`'s `1 HP` to real 4.20 `30/50/70 HP` *(default)*, or keep `1 HP`.
- [ ] **Pantheon Q/E AD ratios:** Verify `.ini` (`1.3` / `0.5`) vs Patch 4.20 notes (`1.4` / `0.6`) when working on Pantheon.
- [ ] **Commit cadence:** One commit per Phase 0 item and one commit per champion *(recommended)*, updating both docs in lockstep.

---

## Phase 0 — Core Engine Foundations (`Server/GameServerLib`)

Do these **in order** before champion-by-champion edits. Run `Server/BotRegression` after every change.

- [x] **0.1 `RemoveShield` 4-arg overload** (`Functions.cs:2027-2034`)
  - **Fix:** Subtract `Math.Min(currentShield, amount)` instead of zeroing the entire shield pool (or migrate callers to the `Shield`-handle overload).
  - **Immediately fixes (8):** `Blitzcrank`, `Janna`, `JarvanIV`, `Kassadin`, `Lux`, `Malphite`, `Morgana`, `Udyr`.
- [x] **0.2 Buff-scoped status flags for C# `BuffScript`** (`Buff.cs`, `Functions.StatusFlags.cs:10-23`, `BuffManager.cs:624-642`)
  - **Fix:** Track `[ThreadStatic] internal static Buff? CurrentlyExecuting;` during `Buff.Activate()` / `Update()`, route `SetStatus` through `buff.SetStatusEffect(...)`, and ignore legacy status writebacks during `Deactivate()` so overlapping CC/stealth/ghost/invulnerable buffs cannot clobber each other.
  - **Immediately fixes (~45+):** `TwistedFate`, `Aatrox`, `Ahri`, `Akali`, `Alistar`, `Amumu`, `Anivia`, `Azir`, `Blitzcrank`, `Caitlyn`, `Cassiopeia`, `Chogath`, `Fizz`, `Gragas`, `Graves`, `Janna`, `JarvanIV`, `Kayle`, `Kennen`, `Leblanc`, `LeeSin`, `Lux`, `Malphite`, `Malzahar`, `Maokai`, `MonkeyKing`, `Morgana`, `Nami`, `Nocturne`, `Orianna`, `Rammus`, `Riven`, `Syndra`, `Talon`, `Teemo`, `Tristana`, `Twitch`, `Udyr`, `Urgot`, `Vayne`, `Vladimir`, `Volibear`, `Warwick`, `Xerath`, `XinZhao`, `Zilean`.
- [x] **0.3 Shared unit-classification helpers** (`AttackableUnit.cs` / shared script helper)
  - **Fix:** Centralize `IsStructureOrWard` / `IsValidEnemyUnit` so scripts consistently exclude `BaseTurret`, `ObjBuilding`, and `Minion { IsWard: true }` (used across ~50+ champions in Phases 1–4).
- [x] **0.4 `ExecutePeriodically` seconds-vs-ms safety** (`Functions.CS.cs:19-34`)
  - **Fix:** Keep ms contract for `CBProject-Converted`, add a clean seconds helper (or migrate `Malzahar` W/E, `Singed` Q/W, `Warwick` E), and audit `executeImmediately: true` extra ticks (`Gangplank` P, `Tristana` E, `Udyr` Q/R, `Urgot` E, `Vladimir` W).
- [x] **0.5 Total-AD percentage helper** (`Functions.Stats.cs:35-42`)
  - **Fix:** Add `IncPercentTotalAttackDamage(unit, delta)` (do not blindly alter bonus-AD-only `IncPercentPhysicalDamageMod`). Unblocks `Riven` R, `MasterYi` E passive, and `Malzahar` grown Voidling.
- [x] **0.6 Post-shield lethal-hit hook** (`AttackableUnit.cs:784-799`)
  - **Fix:** Provide a post-shield lethal check/event so shields fully absorbing a hit don't falsely trigger `Yorick` R or `Zilean` R.
- [x] **0.7 `SetTargetingType` stub** (`Functions.cs:1280-1288`)
  - **Fix:** Implement client-notified targeting change or standardize on `SetSpell` slot swaps (like `OlafAxeRecall`) for `Anivia` Q/R recast UX.
- [x] **0.8 `GetNearestPassablePosition`** (`Functions.cs:1797-1804`)
  - **Fix:** Use `Game.Map.NavigationGrid` exit query instead of returning `position` unchanged. Benefits `TwistedFate` R (`Gate`) and knockbacks/blinks.
- [x] **0.9 Cone & rectangle geometry** (`Functions.CS.cs:51-59, 206-232`)
  - **Fix:** Add `IsInCone(me, target, halfAngleRad, range)` and tighten `GetUnitsInRectangle` (verify untargetable flag lookup for `JarvanIV` E-Q). Benefits `Corki` E, `JarvanIV` E-Q, `Cassiopeia` R, `Sion` Q, `Rumble` Q, `Mordekaiser` E, `MissFortune` Q/R.
- [x] **0.10 `CanSeeTarget` + read-only `SpellData` note** (`Functions.cs:953-959`, `ContentManager.cs:460`)
  - **Fix:** Wire `CanSeeTarget` to real team vision/stealth (`Vayne` P, `Nidalee` P, `MonkeyKing` P, `Volibear` Q, `Warwick` E, `Evelynn` P, `Chogath` R marker, future `Khazix` P). Keep `ContentManager.GetSpellData()` read-only (`Syndra` R rank 3 fix in Phase 2).
- [x] **0.11 `BotRegression` tests for Phase 0**
  - Add targeted unit tests covering 0.1, 0.2, 0.4, 0.6, 0.8, and 0.9.

---

## Phase 1 — P0 Broken Core Gameplay (16 Champions)

Fix one champion at a time — critical/broken skill first, then close remaining skills in the same pass. Details: [CHAMPIONS_PLAN.md](CHAMPIONS_PLAN.md).

- [ ] **1. Twisted Fate (`TwistedFate`)** *(On sandbox, awaiting play-test)* — **R** (`Gate.OnDeactivate` ordering, mid-`EndCast` swap, stuck slot on death, `GetCanCast`, `180/150/120` CD, `5500` cap) → **W** (death slot reset, `BreakSpellShields` on Blue, `OnLaunchAttack` loss) → **E** cleanup & static `States`.
- [ ] **2. Annie (`Annie`)** *(On sandbox, awaiting play-test)* — **R** (`InfernalGuardianBurning` `IncMaxHealth(..., true)` HP loop, port `AnnieTibbersBasicAttack` out of `CBProject-Converted`) → **P/Q/W/R** (no stack on stun-consuming cast, remove shared `charVars.SpellWillStun`).
- [ ] **3. Ashe (`Ashe`)** *(On sandbox, awaiting play-test)* — **Q** (`FrostArrow` `physicalDamageRatio: 1` double-counts Bonus AD) → **P** (no crit waste on structures/wards) → **W** (`1200` length, per-cast `VolleyHits`) → **E/R** (per-cast state, guards).
- [ ] **4. Jinx (`Jinx`)** *(On sandbox, awaiting play-test)* — **Q** (`JinxQAttack`/`JinxQCritAttack` `BaseAD` only; dodge/miss/turret/ward/toggle CD) → **W/E/R** (`BreakSpellShields`, ward guards, `Mines`/`Popped` leaks, `SetRevealSpecificUnit`).
- [ ] **5. Kog'Maw (`KogMaw`)** *(On sandbox, awaiting play-test)* — **W** (`KogMawBioArcaneBarrageAttack` `BaseAD` only) → **P** (`!expired`) → **Q** (`975→1000`, `BreakSpellShields`, per-missile `QHit`) → **E/R** (per-missile state, `BreakSpellShields`, cost mod).
- [ ] **6. Gangplank (`Gangplank`)** *(On sandbox, awaiting play-test)* — **Q** (`2f + GetFlatCritDamageMod` = 4.0×/4.5× crits, `ignoreDamageCrit: true`, `@f2@` gold var) → **P** (`executeImmediately: false`, `DAMAGE_SOURCE_PERIODIC`) → **R** (7s bubble, invulnerable dummies).
- [ ] **7. Skarner (`Skarner`)** *(On sandbox, awaiting play-test)* — **Q** (`STACKS_AND_RENEWS` × `stacks` = 9× stats) → **P** (clean prior stack emitter) → **E/R** (`BreakSpellShields`).
- [ ] **8. Sion (`Sion`)** *(On sandbox, awaiting play-test)* — **R** (human players stuck channeling up to 8s — `StopChanneling` gated behind `if (sion.IsBot)`) → **Q** (80% monster vs 60% minion) → **W** (replace `>= 750f` HP heuristic) → **E** (kicked-minion travel delay).
- [ ] **9. Rammus (`Rammus`)** *(On sandbox, awaiting play-test)* — **Q** (self-roots on impact, unseals slots 1/2/3 unconditionally, `PowerballHit.troy` auto-remove) → **W** (dodge/miss/team/building guards, `DAMAGE_SOURCE_PROC`) → **R** (cap 8 pulses).
- [ ] **10. Twitch (`Twitch`)** *(On sandbox, awaiting play-test)* — **R** (`spellDamageRatio = 1` adds 100% AP as physical dmg; per-missile bolt tracking; dodge/miss guard) → **W** (`BreakSpellShields`).
- [ ] **11. Volibear (`Volibear`)** *(On main, awaiting play-test)* — **Q/W/R** (`OnHitUnit` missing `DAMAGE_SOURCE_ATTACK`) → **P** (don't waste CD on lethal blow) → **Q** (visibility/moving check) → **W** (non-linear base HP) → **E** (skip wards/pets/epic).
- [ ] **12. Taric (`Taric`)** *(On main, awaiting play-test)* — **W** (`ShatterAura` self-referential armor feedback) → **Q** (double CD refund 5s vs 2s, `Global_Heal.troy` on self-cast) → **P** (skip structures/wards), remove `OnDisconnect` slot-6 cast.
- [ ] **13. Fiora (`Fiora`)** *(On main, awaiting play-test)* — **`FioraBasicAttack2`** (drops bonus AD) → **E** (`FioraFlurryDummy` missing × stacks) → **R** (global `StruckDanceTargets`, aborts on primary death, `0.75→0.9` AD, on-hits) → **P** (6th tick, guards) → **Q** (recast timer race) → **W** (stop parrying turrets & small minions).
- [ ] **14. Mordekaiser (`Mordekaiser`)** *(On main, awaiting play-test)* — **W** (castable on enemies!) → **R** (+20% AP/AD buff, ghost stats, R2 control, remove bogus Sunfire aura, post-mitigation `Leech`) → **P** (source filter, spawn >lvl1) → **Q** (global `QSplash`, blind/dodge) → **E** (guards, hit VFX).
- [x] **15. Caitlyn (`Caitlyn`)** *(On main, play-tested)* — **R** (`SpellTargetMissile` cannot be body-blocked by enemy champs) → **P** (miss/ward guards) → **Q** (per-cast `PeacemakerHitCount`) → **W** (3 ticks guaranteed) → **E** (ward guard).
- [ ] **16. Xerath (`Xerath`)** *(On sandbox, awaiting play-test)* — **Q** (fires on CC interrupt, ignores release aim, doesn't lock other spells) → **E** (hitscan → real missile) → **R** (swap to `XerathLocusPulse` 0 mana + move-cancel) → **P** (curved 30..195 table, dodge/miss/ward) → **W** (verify 14..10s CD vs INI `1`, 0.625s delay).

### Playtest Checkpoint #1 (User In-Game)
- [ ] Verify `TwistedFate` R, `Annie` R/P, `Jinx` Q, `KogMaw` W, `Sion` R, `Rammus` Q, `Caitlyn` R, `Xerath` Q/R, and `Draven` Q (`54529bab`) / `Olaf` E (`9f3c5624`).

---

## Phase 2 — High-Impact Script Bugs & Visual Gaps (19 Champions)

Ordered to harvest Phase 0 wins first (`OnTakeDamage`, total-AD helper, `ExecutePeriodically`), then fix missing VFX/recasts/major mechanics:

- [ ] **17. Vladimir (`Vladimir`)** *(On sandbox, awaiting play-test)* — **R** (dead `OnTakeDamage` → `OnPreDamage`/`OnPreMitigationDamage`, 700 clamp, champs-only), **P** (stale bonus subtraction, non-linear HP), **W** (post-mitigation heal, 4 ticks), **Q/E** (guards).
- [ ] **18. Swain (`Swain`)** *(On sandbox, awaiting play-test)* — **E** (dead `OnTakeDamage` → `OnPreDamage`/`OnPreMitigationDamage`), **R** (per-missile heal tracking, t=1s mana ramp), **W/E/R** (add missing `SpellEffectCreate` visuals), **Q** (`BreakSpellShields`).
- [ ] **19. Talon (`Talon`)** *(On sandbox, awaiting play-test)* — **E** (dead `OnTakeDamage` → `OnPreDamage`/`OnPreMitigationDamage`), **W** (`0.3→0.6` bonus AD per pass), **Q** (`bleedDuration`-driven ticks/bubble), **R** (clean 5 static dicts).
- [ ] **20. Zed (`Zed`)** *(On sandbox, awaiting play-test)* — **R** (`OnTakeDamage` → `OnPreMitigationDamage`, pop only on `expired`, CDR fallback, 0.75s dash), **Q** (60% passthrough reduction), **W** (CDR fallback, clamped spawn), **P/E** (guards, 5 static dicts).
- [ ] **21. Riven (`Riven`)** *(On sandbox, awaiting play-test)* — **R** (Phase 0.5 `+20%` total AD), **Q3** (`OnMoveEnd` slam, not fixed `0.28s` timer), `ConditionalWeakTable`.
- [ ] **22. Master Yi (`MasterYi`)** *(On sandbox, awaiting play-test)* — **E** (Phase 0.5 `+10%` total AD, skip structures), **P** (2nd hit on-hits, `ScriptedAttack`, dodge/miss Q refund), **W** (skip true dmg, stop leaking `Meditate_eff.troy`), **Q/R** (guards, AS-slow immunity).
- [ ] **23. Malzahar (`Malzahar`)** *(On sandbox, awaiting play-test)* — **W/E** (`GetGameTime()` vs `ExecutePeriodically` double-tick), **P** (Voidling `+50%` total AD & Armor), **Q/W/E/R** (`BreakSpellShields`, clamps, QSS/range R break, spawn buffs).
- [ ] **24. Heimerdinger (`Heimerdinger`)** *(On sandbox, awaiting play-test)* — **W/E** (real missiles/VFX replacing invisible `TestCube`s, monster repeat scaling, `dt` clamp, E `expired`), **R** (`SetPARCostInc` clamp), **Q** (0-kit no-CD, target priority, cannon/beam VFX).
- [ ] **25. Karma (`Karma`)** *(On sandbox, awaiting play-test)* — **Q** (real `KarmaQMissile`/`Mantra` replacing hitscan+timer, mult slow, `LineWidth=90`), **W** (reveal tether), **P** (dodge/miss), **R** (`ActiveRank` race).
- [ ] **26. Nunu (`Nunu`)** *(On sandbox, awaiting play-test)* — **Q** (`Consume_tar.troy` → `yeti_Consume_tar.troy`, structure guard on `NunuQBuffOther`), **P** (dodge/miss, cost mod), **E** (`physicalDamageRatio: 0`), **R** cleanup.
- [ ] **27. Udyr (`Udyr`)** *(On sandbox, awaiting play-test)* — **R** (`PhoenixBreath_cas.troy` → `Udyr_PhoenixBreath_cas.troy`, 5 ticks, guards), **Q/W/E/R** (dodge/miss, Q 4 ticks, 6s Bear stun CD, post-mitigation W lifesteal), **P** (flat stance lockout).
- [ ] **28. Sivir (`Sivir`)** *(On sandbox, awaiting play-test)* — **R** (`OnTheHuntAuraBuff` decay phase — `RENEW_EXISTING` resets `lifeTime`), **E** (`SpellShield` single-hit window), **Q** (per-cast falloff, `BreakSpellShields`), **W** (optional crit parity).
- [ ] **29. Rumble (`Rumble`)** *(On sandbox, awaiting play-test)* — **E** (`RumbleGrenadeSlow` double-mult + per-missile DZ snapshot), **R** (`maxStack > 1`), static `States`.
- [ ] **30. Morgana (`Morgana`)** *(On sandbox, awaiting play-test)* — **R** (`625→1050` break range, `expired`, vision), **W** (`0.5s` / 10 ticks, `STACKS_AND_OVERLAPS`), **E** (`FLEE`/`POLYMORPH`, `shieldHealth > 0`, Phase 0.1 `RemoveShield`).
- [ ] **31. Nami (`Nami`)** *(On sandbox, awaiting play-test)* — **W** (`BounceRadius=375→725`, per-cast `Hits`), **Q** (~0.875s travel, orphan `TestCube` cleanup, dedupe stun), **R/P** (self-haste, building guard), Q/W/R/P VFX.
- [ ] **32. Nasus (`Nasus`)** *(On sandbox, awaiting play-test)* — **Q** (real kill check, `+25` range, replace `>= 750f`, ward stacks), **W** (mult slow), **R** (post-mitigation AD), **E** (5 ticks), **P** (bot auto-Q silence/Sheen).
- [ ] **33. Ahri (`Ahri`)** *(On sandbox, awaiting play-test)* — **Q** (`AhriOrbReturnDead` null `TargetUnit`), **E** (Charm double-slow), **W/R** (ranges `725/750`/`800`, W orbiting VFX), **P** (ward guard, consume on hit), 5 static dicts.
- [ ] **34. Fizz (`Fizz`)** *(On sandbox, awaiting play-test)* — **E** (untargetable only, not invulnerable; keep until E2 lands; remove static `Recasted`), **R** (dummy ground fish, QSS drop, per-missile `attached`), **W** (6 ticks), **Q** (arrival dmg, guards).
- [ ] **35. Syndra (`Syndra`)** *(On sandbox, awaiting play-test)* — **P/R** (stop mutating shared `SpellData.CastRange[3]`), **W** (`GrabbableUnits`, `ClearHeld` on death, hold until throw lands), **R** (missiles, dead checks), **E** (INI values), `SyndraFollower` (null-checks / orbiting spheres).

---

## Phase 3 — Remaining "Needs Fixes" Scripted Champions (44 Champions)

### Batch 3A — Forms, Clones, Pets & Tethers (7)
- [ ] **36. Shyvana (`Shyvana`)** *(On sandbox, awaiting play-test)* — **R** (preserve Q/W/E CDs across form swap), **Q/W**, static `States`.
- [ ] **37. LeBlanc (`Leblanc`)** *(On sandbox, awaiting play-test)* — **E/RE** (separate buff so double-chain works + tether beam), **W/RW** (dash-arrival gate, return `CanCast`), **Q/RQ/W/RW/E/RE** (`BreakSpellShields`, dead/team guards), 3 static dicts.
- [ ] **38. Shaco (`Shaco`)** *(On sandbox, awaiting play-test)* — **R** (remove phantom 15% DR + clone recast control), **P** (AA/E filter), **E** (mult slow, missile), **W/Q**.
- [ ] **39. Yorick (`Yorick`)** *(On sandbox, awaiting play-test)* — **R** (Phase 0.6 post-shield trigger, team check, pet control), **E** (post-mitigation heal, dodge/miss), **Q/W**, ghoul HP scaling.
- [ ] **40. Orianna (`Orianna`)** *(On sandbox, awaiting play-test)* — **Q** (in-flight ball position, `135f` width, death cleanup), **E** (sync flight + VFX, `115f` width), **R** (carrier indicator), **W** (red FX), `ConditionalWeakTable`.
- [ ] **41. Azir (`Azir`)** *(Started, not finished)* — **W** (avoid accidental turret consume in 300f, range sync), **P** (verify `Turret.lua` / Sun Disc), **R** (dash-crossing block), ward guards, `ConditionalWeakTable`.
- [ ] **42. Nidalee (`Nidalee`)** *(Not started)* — **P** (`CanSeeTarget` + ghosting), **Q** (per-missile `JavelinOrigin`), **W** (remove trap FX), **Cougar Q** (`+75` range, dodge/miss, expiry CD), **Cougar W/E** (CDR on Pounce refund, `GetCanMove`).

### Batch 3B — Dashes, Knockups, Hooks & Positioning (8)
- [ ] **43. Lee Sin (`LeeSin`)** *(Not started)* — **Q2/W1** (homing/interrupt, W1 ally check), **R** (`Champion` guard, knockup motion), **E1** (`!IsDead`), **Q2** (neutral 400 cap), static `States`.
- [ ] **44. Jarvan IV (`JarvanIV`)** *(On sandbox, awaiting play-test)* — **R** (recast collapse, CD on cast, landing distance, `KNOCKUP`/`KNOCKBACK` immunity), **E-Q** (`GetUnitsInRectangle` flag), **P** (dodge/miss/crit), **W** (true dmg + Phase 0.1).
- [ ] **45. Gragas (`Gragas`)** *(Started, not finished)* — **Q** (monster penalty, mult slow, `InFlight`/swap race, INI CD), **W** (dodge/miss/ward), **E** (`GetCanMove`, `OnMoveFailure`), **R** (`InFlight`, guards).
- [ ] **46. Alistar (`Alistar`)** *(On sandbox, awaiting play-test)* — **E** (refund on any nearby enemy death in 575f), **W** (WQ combo + chase), **Q** (`!expired`), **P** (ward guard).
- [ ] **47. Wukong (`MonkeyKing`)** *(On sandbox, awaiting play-test)* — **Q/E/R** (`CastingBreaksStealth = true`), **P** (`CanSeeTarget`), **E** (home/interrupt, guards), **R** (`BreakSpellShields`, knockup, seal Q/W/E).
- [ ] **48. Diana (`Diana`)** *(On sandbox, awaiting play-test)* — **W** (3rd-orb shield add-to-remaining + 5s refresh), **Q/E** (reveal + VFX), **R** (caster death, guards), **P** (`ObjBuilding`/ward, FX), 5 static dicts.
- [ ] **49. Nocturne (`Nocturne`)** *(On sandbox, awaiting play-test)* — **E** (4 ticks, tether beam, 465 vs 525 leash), **R** (CC immunity, recall leash), **W** (spell-only block, block FX), **Q** (per-missile `lastTrailPos`, `DuskTrails`).
- [ ] **50. Renekton (`Renekton`)** *(Not started)* — **W** (split into 2 / 3 real hits), **Q** (post-mitigation heal), **E** (`150f→50` width, sync dash, unconditional `RestoreSlice`), **P** (ward Fury, `ConditionalWeakTable`).

### Batch 3C — Shields, Absorbs, DoTs & Zones (9)
- [ ] **51. Lux (`Lux`)** *(On sandbox, awaiting play-test)* — **W** (Phase 0.1, per-cast `ShieldContexts`, dead return), **E** (missile delay, vision, `275` vs `350`), **Q** (per-cast `BindingContexts`, guards), **P** (`DAMAGE_SOURCE_ATTACK`).
- [ ] **52. Malphite (`Malphite`)** *(On sandbox, awaiting play-test)* — **P** (Phase 0.1), **Q** (move MS to Malphite, `BreakSpellShields`), **R** (impact on `OnMoveEnd`, CC immunity, vertical knockup), **W/E** (crit/on-hit, guards).
- [ ] **53. Maokai (`Maokai`)** *(On sandbox, awaiting play-test)* — **R** (check **attacker** is turret, free toggle-off, mirror match), **P** (mirror, `DAMAGE_SOURCE_ATTACK`, `readyFx`), **Q/E** (guards, flat `Y`).
- [ ] **54. Garen (`Garen`)** *(On sandbox, awaiting play-test)* — **E** (6 ticks, CD start, ward slow/dmg, crit formula), **W** (`TotalBonus`), **Q** (`BreakSpellShields`, `ApplySilence`), **P** (`IsEpicMonster`), remove `Info` log spam.
- [ ] **55. Kennen (`Kennen`)** *(On sandbox, awaiting play-test)* — **E** (half dmg to minions only, cost reset, CD start), **W** (`DAMAGE_SOURCE_ATTACK`, no turret waste, `BreakSpellShields`), **Q/W/E/R** (shared `ApplyMark`, `!IsDead`, null missile).
- [ ] **56. Galio (`Galio`)** *(On sandbox, awaiting play-test)* — **E** (throttle invulnerable trail minions, `TargetExecute`, `Effect2Amount`, drop `GetChampionBySkinName`), **R** (re-taunt cap, post-shield `hitCount`, ward), **Q/P**.
- [ ] **57. Brand (`Brand`)** *(On sandbox, awaiting play-test)* — **P** (4 ticks = 8% max HP), **R** (per-cast `WildfireBounces`, ward/targetable), **Q/W/E** (guards).
- [ ] **58. Anivia (`Anivia`)** *(On sandbox, awaiting play-test)* — **Q/R** (Phase 0.7 or `SetSpell` swap, instant-recast/guards), **W** (verify wall visibility), **R** (dedupe Chilled).
- [ ] **59. Singed (`Singed`)** *(On sandbox, awaiting play-test)* — **Q/W** (`GetGameTime()` vs `ExecutePeriodically` at 4 lines), **E** (root on landing, `BreakSpellShields`), **W** (`ActivePools` by entity `NetId`), spawn buffs.

### Batch 3D — Marksmen, Auto-Attack Overrides & On-Hits (7)
- [ ] **60. Graves (`Graves`)** *(On sandbox, awaiting play-test)* — **R** (primary dmg on first enemy only), **W** (missile VFX, 950 range, dummy host), **Q** (per-missile `BuckshotHits`), **P** (post-dodge/miss Grit).
- [ ] **61. Ezreal (`Ezreal`)** *(On sandbox, awaiting play-test)* — **Q/W/R** (per-missile/cast state off `SpellScript`), **R** (1.0s channel), **W/R** (stack per hit), **E** (walkability + VFX), guards.
- [ ] **62. Vayne (`Vayne`)** *(Not started)* — **E** (per-cast `From`, guards, dynamic wall-stun timer), **W** (caster-scoped stack removal, clean `LastTarget`), **Q/R** (`OverrideAutoAttack`, stealth break on cast).
- [ ] **63. Teemo (`Teemo`)** *(Not started)* — **R** (`TryBounce` decision, textures, radius), **E** (`ObjBuilding`/wards, `OverrideAutoAttack`), **P** (`!IsDead`, typo/icon, `BrokeAtByOwner`).
- [ ] **64. Irelia (`Irelia`)** *(Not started)* — **W** (dodge/miss/structure/ward guards), **R** (post-mitigation heal, guards), **Q** (dash tracking, `BreakSpellShields`), **E** (425 vs 325).
- [ ] **65. Jax (`Jax`)** *(On sandbox, awaiting play-test)* — **W** (no structure/ward waste), **E** (`TriggersSpellCasts = false`, turret dodge, guards, dedupe), **Q** (`OnMoveFailure`, guards), **R** (guards, dead `BaseAD` ExtraSpells).
- [ ] **66. Kayle (`Kayle`)** *(On sandbox, awaiting play-test)* — **E** (dodge/miss/dead/structure/ward guards, crits, `OverrideAutoAttack`), **P** (`DAMAGE_SOURCE_ATTACK`, dodge/miss), **R** (`owner` FX), **Q** (`BreakSpellShields`).

### Batch 3E — Mages, Supports, Tanks & Remaining (13)
- [ ] **67. Vel'Koz (`Velkoz`)** *(Not started)* — **Q** (stop server missile after split, FX lifetimes), **R** (rotating beam FX, cursor tracking, recast cancel, 2.6s), **W/E** (680f query, snapshot rank, delay, FX), **P** (`VelkozResearchProc`).
- [ ] **68. Viktor (`Viktor`)** *(Not started)* — **P** (Prototype Hex Core + per-augment upgrades), **R** (`PersistsThroughDeath`, elapsed CD, 700 clamp, red FX), **W** (700 clamp, red FX, immediate tick), **E** (snapshot rank, 4 static dicts), **Q** (ward, AA source).
- [ ] **69. Warwick (`Warwick`)** *(Not started)* — **P** (`DAMAGE_SOURCE_ATTACK`, dodge/miss, static `Instances`, spawn buffs), **Q** (post-mitigation heal, guards), **E** (`ExecutePeriodically` `:397`, skip stealth, `RENEW_EXISTING`), **R** (no double Eternal Thirst, item on-hits).
- [ ] **70. Katarina (`Katarina`)** *(Not started)* — **Q** (per-cast `ActiveQChains`, mark snapshot), **R** (fields off `SpellScript`, `Internal_50MS`), **Q/W/E/R** (`BreakSpellShields`, ward guards), static dicts.
- [ ] **71. Kassadin (`Kassadin`)** *(Not started)* — **P/W** (`DAMAGE_SOURCE_ATTACK`, ward guard), **E** (`CanCast()` charges, mirror sensor, `Instances`), **Q** (Phase 0.1), **E/R** (guards).
- [ ] **72. Leona (`Leona`)** *(On sandbox, awaiting play-test)* — **Q** (`DAMAGE_SOURCE_ATTACK`, dmg inside `!IsBuilding`, `!IsDead`), **W** (no self-resist double count, `expired`, `450` vs `500`), **E** (`CanCast`, team/dead/max-range, per-cast `ZenithLastChamp`), **R** (`!IsDead`).
- [ ] **73. Sejuani (`Sejuani`)** *(On sandbox, awaiting play-test)* — **P** (slow-resist feedback loop & `%` MS), **W** (4 ticks, AA crit), **Q/E/R** (`BreakSpellShields`), static dicts.
- [ ] **74. Akali (`Akali`)** *(On sandbox, awaiting play-test)* — **W** (dummy host, 700 clamp, ward guard), **R** (`DoesntBreakShields = false`, alive on arrival), **P** (guards), **Q** (mark snapshot).
- [ ] **75. Amumu (`Amumu`)** *(On sandbox, awaiting play-test)* — **E** (`DAMAGE_SOURCE_ATTACK` CD refund), **Q** (`GetCanCast`), **P/Q/W/E/R** (ward guards, `DAMAGE_SOURCE_ATTACK`).
- [ ] **76. Evelynn (`Evelynn`)** *(Not started)* — **P** (turrets/pink wards/true sight), **Q** (per-missile `SpikeHits`, null key `0`, ward), **E** (abort mana refund, `BreakSpellShields`), **R** (650 clamp, `BreakSpellShields`, VFX, shield deplete).
- [ ] **77. Fiddlesticks (`FiddleSticks`)** *(Not started)* — **W** (post-mitigation heal, True Sight, `BreakSpellShields`), **E** (per-missile bounce count, prioritize unhit, guards), **R** (10 ticks, clamp/walkability), **P/Q** (guards).
- [ ] **78. Pantheon (`Pantheon`)** *(Not started)* — **R** (unseal Q/W/E if `PantheonRFall` fails, 5500 clamp, landing VFX), **P** (ignore lane minions), **E** (preserve Sheen/IE, skip buildings, cone VFX), verify Q/E ratios.
- [ ] **79. Trundle (`Trundle`)** *(Not started)* — **P** (prune `listening` `HashSet`), **W** (ground VFX, `CastRadius[0]`), **E** (icon, `CastRadius[0]`, unmovable guard), **Q** (guards, `OverrideAutoAttack`), **R** (dead guards).

---

## Phase 4 — Polish & Verification Pass on "Solid Baseline" Champions (22 Champions)

### Batch 4A — Recently Tuned / Very Clean (7)
- [ ] **80. Draven (`Draven`)** *(On sandbox, awaiting play-test)* — `54529bab` already fixed Q case lookup & removed bot mode; switch E to mult slow, drop `Info` log spam, add R guards.
- [ ] **81. Olaf (`Olaf`)** *(On sandbox, awaiting play-test)* — `172471eb` already confirmed `OlafAxeRecall` & removed `OLAF_RECALL`; stop HP cost deducting from `TotalHeal`, note W regen limitation.
- [ ] **82. Shen (`Shen`)** *(Not started)* — Ki Strike 8 vs 9s, scope E DR to Shen, player playtest R cancel.
- [ ] **83. Sona (`Sona`)** *(Not started)* — Q Staccato `1.40→1.50`, `+0.5s` aura extensions, E mult slow.
- [ ] **84. Soraka (`Soraka`)** *(Not started)* — `EZone` `maxStack`, expiry `BreakSpellShields`, verify 9 GW buff names.
- [ ] **85. Ryze (`Ryze`)** *(Not started)* — `BreakSpellShields` Q/W/E, `IsDead`, throttle tooltip var.
- [ ] **86. Zilean (`Zilean`)** *(Not started)* — Phase 0.6 shield check on R, ally/champ guard on R, Q double-bomb death/mirror, 3-2-1 aggro tick.

### Batch 4B — Minor Guards & Cleanup (7)
- [ ] **87. Aatrox (`Aatrox`)** *(On sandbox, awaiting play-test)* — `172471eb` removed `TraceQ`; add P/W `IsWard` guard, decide R minion fear/growth, verify `AatroxW2` + `{skin}` `.troy`s.
- [ ] **88. Blitzcrank (`Blitzcrank`)** *(Started, not finished)* — Phase 0.1 `RemoveShield`, E/R ward guards, E dodge/miss.
- [ ] **89. Cho'Gath (`Chogath`)** *(Not started)* — R FoW/stealth/shield marker check, ward/clone guards, `SpellToggleSlot=3`.
- [ ] **90. Corki (`Corki`)** *(Not started)* — E real cone (Phase 0.9), R HUD ammo + Big One counter, W dash speed/lifecycle, level-up race.
- [ ] **91. Dr. Mundo (`DrMundo`)** *(Not started)* — Q `975→1050` & ward guard, W initial tick cost, move `IncHealth` out of `OnUpdateStats`.
- [ ] **92. Janna (`Janna`)** *(Not started)* — Phase 0.1 `RemoveShield`, E true dmg, R 6 vs 7 ticks, `ActiveGale` cleanup.
- [ ] **93. Karthus (`Karthus`)** *(Not started)* — Q/W/E/P ward guards, `BreakSpellShields` Q/W/R, W dummy host, move `castFx` off `SpellScript`.

### Batch 4C — Final Baseline Sweep (8)
- [ ] **94. Cassiopeia (`Cassiopeia`)** *(Not started)* — ward guards Q/W/R, Twin Fang reset feel, `Cassiopeia_Death` check.
- [ ] **95. Miss Fortune (`MissFortune`)** *(Not started)* — Q `BreakSpellShields` & cone priority, E `out _` emitter & 12 ticks.
- [ ] **96. Poppy (`Poppy`)** *(Not started)* — Q/W dodge/miss, E homing + `OnMoveFailure`, spawn buffs.
- [ ] **97. Tristana (`Tristana`)** *(Not started)* — E `OnHeal` GW + 5 ticks + AA-only passive.
- [ ] **98. Tryndamere (`Tryndamere`)** *(Not started)* — P dodge/miss, W mult slow + 830, R `minHp` decision.
- [ ] **99. Urgot (`Urgot`)** *(Not started)* — E 10 ticks + grenade VFX, R seal summoners.
- [ ] **100. Veigar (`Veigar`)** *(Not started)* — spawn buffs, E dash-tunneling prev-radius check, static `Instances`.
- [ ] **101. Xin Zhao (`XinZhao`)** *(Not started)* — static `States`, ward guards, E landing sync, Q CD timing.

---

## Phase 5 — Unimplemented Group 8 Champions (21 Champions, Simple → Complex)

Each remains disabled in `Launcher/ChampionCatalog.cs` until `CharScript` + Passive + Q/W/E/R + `ExtraSpells` + VFX + headless test are done.

### Batch 5A — Straightforward Kits (6)
- [ ] **102. Darius (`Darius`)** *(Out of scope (disabled))*
- [ ] **103. Varus (`Varus`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*
- [ ] **104. Ziggs (`Ziggs`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*
- [ ] **105. Nautilus (`Nautilus`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*
- [ ] **106. Hecarim (`Hecarim`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*
- [ ] **107. Vi (`Vi`)** *(Out of scope (disabled))*

### Batch 5B — Moderate Mechanics / Shields / Hooks / Traps (7)
- [ ] **108. Braum (`Braum`)** *(Out of scope (disabled))*
- [ ] **109. Lissandra (`Lissandra`)** *(Out of scope (disabled))*
- [ ] **110. Lucian (`Lucian`)** *(Out of scope (disabled))*
- [ ] **111. Lulu (`Lulu`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*
- [ ] **112. Thresh (`Thresh`)** *(Out of scope (disabled))*
- [ ] **113. Zac (`Zac`)** *(Out of scope (disabled))*
- [ ] **114. Zyra (`Zyra`)** *(Out of scope (disabled))* *(data in `DATA/Spells/`)*

### Batch 5C — High-Complexity Stealth / Evolution / Multi-Form / Custom Physics (8)
- [ ] **115. Kha'Zix (`Khazix`)** *(Out of scope (disabled))* — evolution + isolation
- [ ] **116. Rengar (`Rengar`)** *(Out of scope (disabled))* — Ferocity + brush leap
- [ ] **117. Quinn (`Quinn`)** *(Out of scope (disabled))* — `QuinnValor` form
- [ ] **118. Jayce (`Jayce`)** *(Out of scope (disabled))* — Cannon/Hammer 6-skill kit
- [ ] **119. Elise (`Elise`)** *(Out of scope (disabled))* — `EliseSpider` + spiderlings
- [ ] **120. Gnar (`Gnar`)** *(Out of scope (disabled))* — `GnarBig` + Rage Gene
- [ ] **121. Yasuo (`Yasuo`)** *(Out of scope (disabled))* — Wind Wall + Flow + Q3 + R
- [ ] **122. Kalista (`Kalista`)** *(Out of scope (disabled))* — Martial Poise + Oathsworn + Rend + Sentinel

---

## Verification Workflow

```powershell
# First-time setup in Game-Sandbox
powershell -ExecutionPolicy Bypass -File tools/setup.ps1 -NoClient

# Build server into Game-Sandbox\Runtime\Server
dotnet build Server\GameServerConsole\GameServerConsole.csproj -c Debug -o Runtime\Server -p:NuGetAudit=false

# Regression suite (required after every Phase 0 / GameServerLib edit)
$out = Join-Path $env:TEMP "ChronobreakBotRegression"
dotnet build Server/BotRegression --artifacts-path $out -p:NuGetAudit=false
if ($LASTEXITCODE -eq 0) { dotnet "$out/bin/BotRegression/debug/BotRegression.dll" }
```
