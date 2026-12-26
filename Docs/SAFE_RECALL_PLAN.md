# Safe Recall & Active Recall Monitoring Plan

Status: Approved for implementation in `Game-Sandbox` (Map 11).

## Design Decisions
1. **Brush preference when pushed:** When a laner is pushed near the enemy tower and the enemy laner is dead/missing, prefer ducking into a nearby safe brush (faster tempo, human-like) rather than walking all the way back to the outer turret.
2. **Rock-solid across all skill levels:** Recall safety checks, dive/flank detection, skillshot/global-ult dodging during recall, and escalation apply uniformly to all `BotSkill` tiers (no artificial weakening on lower tiers).
3. **Fog-of-war fairness:** Use only what the bot's team can actually see (`IsVisibleByTeam(Owner.Team)`), static map geometry (turrets, walls, `JungleCamps.Brushes`), and `_memory.Sightings` / `_memory.ApproachRisk`. Never read enemy vision directly to cheat-detect hidden wards.

## Root Causes Replaced
1. **Split recall paths:** `GoHome()` (triggered at `hp <= RecallHealth` or by junglers) pressed `B` anywhere once enemies were `> 1000u` away and `!TestUnitUnderAttack`, bypassing `RecallSpot()`, allied turrets, enemy minions, enemy turrets, and brush cover.
2. **Artificial blindness:** `enemiesNear` was filtered to `SightRange = 1200f`, making the `1500f` safety check dead logic and ignoring visible enemies who can easily cover 2,500–2,800u during the 8s recall channel.
3. **Static `RecallSpot()` & re-approach loop:** One hardcoded point (`AllyTurretProgress - 750f`) never checked if the turret was diveable, never considered brushes or Tier 2 fallback, and canceling walked right back to the same threatened spot.
4. **No channel monitoring:** Fast-tick skillshot dodge was skipped while recalling, `Decide()` returned early before dodge/defense checks, `GoHome()` only canceled on `TargetUnit == Owner`, and neither path issued an immediate flee order on cancel or considered remaining channel time.

## Architecture: `GenericBot.Recall.cs`
A single `Recall` module owned by each `GenericBot` handles both `RecallUrgency.Voluntary` and `RecallUrgency.Emergency`.

### State Machine
- `None` — not recalling.
- `MovingToSpot` — walking to chosen `TargetSpot` (`TargetTier`, `EscalationLevel`). Re-validates every ~0.35s so the bot re-plans/escalates before arriving if the situation changes.
- `Channeling` — actively channeling `BluePillSlot`. Monitored on both fast tick (every engine tick) and decision tick (0.1s).
- `Evading` — brief separation window (~1.2s) after aborting a threatened recall; forces escape movement and blocks `MayLastHit()`.

### Candidate Generation
1. **Tier 1 (Behind nearest standing allied turret):** 450–750u behind turret toward base, offset perpendicularly off the lane line (Support offset wider so ADC/Support don't stack).
2. **Tier 2 (Behind deeper allied turret):** Next standing allied turret toward base (automatically wins when Tier 1 is diveable, sieged, or compromised).
3. **Brush (`JungleCamps.Brushes`):** Walkable interior brush cells (`WardCells`) within ~1,800u. Hard-rejected if inside enemy turret range, within ~650u of visible enemy champions/minions, or if the path runs closer to a visible enemy. Heavily penalized if an enemy has close clear LoS (`< 1200u`, no wall) to the brush ("watched walking in"). Strongly favored when pushed far out with the enemy laner dead/missing, or for junglers/roamers in own jungle.
4. **Jungle Wall Pocket (fallback):** Walkable spot toward own base behind a terrain wall (`IsAnythingBetween`) relative to the nearest threat, never in river or an active camp pit.
5. **Walk Straight Home:** Dynamic time comparison: if `walkHomeTime <= bestRecallTime + 1.5s`, walk straight to fountain instead of channeling.
6. **Recall In Place (strict gate):** Allowed only when already inside a qualifying safe position (behind an unthreatened allied turret, safe brush, or deep fog far from waves/enemies) that passes safety scoring.

### Safety vs. Cost Scoring
Evaluated over exposure window `W = TravelTime(me -> P) + 8.0s` using:
- **Enemy time-to-intercept (ETA)** across all visible enemy champions within ~3,200u (using attack range, max spell reach, and effective closing speed), plus recently vanished enemies from `_memory.Sightings` (expanding uncertainty circle).
- **Turret deterrence & diveability:** Strong bonus behind a standing allied turret unless diveable (`>= 2` enemy minions in turret range, outnumbered by visible enemies, critical HP `< 0.25f`, or turret HP `< 15%`).
- **Minion vision & wave arrival:** Hard penalty if visible enemy minions are within ~1,100u or marching down the lane to arrive within 8s.
- **Brush concealment:** Bonus for uncompromised brush cover; heavy penalty for open lane/river exposure within 1,200u of threats.
- **Path safety:** Penalize/reject paths crossing enemy turret range or moving closer to a visible enemy.
- **Memory & compromised spots:** Apply `_memory.ApproachRisk(P, now)` and exclude/penalize spots in `CompromisedSpots` (15s expiry).
- **Travel cost & personality:** Moderate penalty for travel time; modest `Caution` scaling on safety margin above a hard minimum floor.

### Active Monitoring
- **Fast tick (every engine tick while channeling):**
  - Check incoming `SpellLineMissile` and visible enemy cast windups using `Reactions.Sidestep`.
  - Compare `impactTime` vs. `recallRemaining = recall.ChannelDuration - recall.CurrentChannelDuration`.
  - If `recallRemaining < impactTime - 0.15f`: hold channel and finish teleport.
  - Otherwise: cancel, dodge immediately (no skill-tier miss roll), mark compromised, escalate, trigger reactive shield/summoners if lethal.
  - Handle periodic DoT at critical HP by triggering Heal/Barrier/Shield without unnecessarily canceling if safe.
- **Decision tick (0.1s while channeling):**
  - **Almost-done guard:** If `recallRemaining <= 0.6s` and no enemy is already in range (and no imminent missile hit), hold and finish.
  - **Under allied turret:** Abort on dive (enemy in turret range, minions enabling dive + enemy converging, flanker behind turret / between us and Tier 2, or `2+` enemies converging) when `enemyETA <= recallRemaining + 0.8s`.
  - **Inside brush:** Hold if an enemy walks past outside; abort if an enemy heads directly into the brush (heading dot `> 0.5` and `enemyETA <= recallRemaining + 0.6s`), closes within `500u`, or casts into it.
  - **Open ground:** Abort if any visible enemy approaches with `enemyETA <= recallRemaining + 1.0s`, or an enemy minion is within `650u` and closing.
  - Always honor `TestUnitUnderAttack(Owner)`.
- **Same-tick escalation:** On abort, cancel (`OrderType.Stop` + `ResetOrderThrottle()`), record compromised spot, increment `EscalationLevel` (`0 -> 1 -> 2`), use reactive defenses if threatened, and issue the escalated fallback move immediately on the same tick.

### `Decide()` Priority Fix
- Allow `UseReactiveDefense()` and enemy-turret-aggro escape (`underTower`) to run even when `hp <= RecallHealth`, so a low-HP bot tanking an enemy turret escapes turret range instead of calling recall directly inside it.
- Keep `MayLastHit()` disabled during `Emergency` recall and `Evading` states.

## Verification
- Add `Server/BotRegression/RecallTests.cs` covering:
  1. Low-HP bot in open lane refuses to recall at ~1050u from enemies and walks behind turret.
  2. Pushed laner with enemy laner gone prefers a nearby safe brush over walking all the way to outer turret.
  3. Bot behind outer turret escalates to Tier 2 / safe brush when enemies + wave threaten a dive.
  4. Flanked bot escapes away from the flanker rather than into them.
  5. Channeling bot dodges incoming skillshot/global ult when `impactTime < recallRemaining`, holds when `recallRemaining < impactTime`.
  6. Channeling bot in unseen brush holds when an enemy walks past outside, aborts when the enemy heads into the brush.
  7. Jungler recalls in an own-side brush / safe pocket rather than open river.
  8. All skill tiers (0, 1, 2) apply the same rock-solid recall dodge and safety checks.
- Build via `tools/deploy.ps1` and run `BotRegression` in `Game-Sandbox`.
