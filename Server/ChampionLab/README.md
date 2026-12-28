# ChampionLab

Runs one champion's abilities on Map 11 without the game client: fixed 60 Hz timestep, seeded random, every AI paused
(only the scenario acts; pets such as Tibbers keep theirs), no minion waves or jungle camps.

## Run

```
dotnet build Server/ChampionLab --artifacts-path <dir> -p:NuGetAudit=false -v q -clp:ErrorsOnly
<dir>/bin/ChampionLab/debug/ChampionLab.exe scenario.txt
<dir>/bin/ChampionLab/debug/ChampionLab.exe -e "champion Annie; enemy e1 Garen; cast q e1; wait 2"
<dir>/bin/ChampionLab/debug/ChampionLab.exe --smoke Annie
<dir>/bin/ChampionLab/debug/ChampionLab.exe --smoke-all --parallel 4 --out <dir>/smoke
```

Exit code: 0 ok, 1 an `expect` failed, 2 an exception was logged, 3 the scenario is wrong. The content folder is the
one of the checkout it was built from (`--content <GameClient>` overrides it). Parallel runs are safe.

## Scenario

One statement per line; `#` after a space (or at the start) begins a comment. Positions are `x,y` relative to an open spot in the middle of the bottom
lane (+x runs along the lane), a unit name, or `unit+dx,dy`. Keep `|x|` and `|y|` small: walls are near (`|y| < 500`).

**Units.** Champions must be named here (`me` is the one under test; a second copy is just `enemy e2 <same champion>`):

```
champion Annie [level=18] [ranks=5,5,5,3|max] [items=3089,3157] [ap= ad= crit=0.5 cdr=0.4 armor= mr= bonushp= as=] [hp=] [at=0,0] [summoners=SummonerFlash,SummonerHeal]
enemy e1 Garen [same keys] [attacks=me]
ally a1 Janna
minion m1 enemy|ally [melee|ranged|siege|super] [at=] [hp=] [level=] [attacks=]
monster j1 SRU_Gromp [at=] [hp=] [level=]
ward w1 enemy|ally [stealth]
turret t1 enemy|ally [invulnerable] [attacks=]
seed 1 | tickrate 60 | nocooldowns | nomana | origin x,y
```

`hp=` above the unit's maximum raises the maximum, so a dummy survives. Units are passive unless `attacks=`.
Units the scripts create are named `<Model>#1` (also `pet`).

**Actions** run in order; only `wait` advances time. Prefix `e1:` (any unit name) to make that unit act instead of `me`.

```
cast q|w|e|r|d|f|item1..item6|trinket [unit|x,y] [end=x,y] [force]   # recast is the same
attack <unit> | move <pos> | stop | level <slot> | teleport <unit> <pos>
wait <seconds> | wait idle            # until not casting, channelling or dashing
cc <unit> stun|root|silence|knockup <s> | cc <unit> slow <s> 0.4
buff <unit> <BuffName> <s> [stacks=] [from=] | unbuff <unit> <BuffName>
damage <unit> <n> physical|magic|true [from=] [source=attack]
shield <unit> <n> | set <unit> hp|mana <n|50%> | reset <unit> | kill <unit> | respawn <unit>
mark | note text
```

`cast` sends the client's own cast packet. Presses the client would not send (unlearned or sealed slot, a unit the spell's
flags forbid) are refused first; `force` skips that check. A cast is `ACCEPTED`, `QUEUED` (walking into range) or `REFUSED`
with the likely reasons.

**Expectations.** Numbers accept `n` (with `tol=`), `>n` or `<n`.

```
expect damage <unit> <n> [raw|health] [by=ScriptName] [from=unit] [type=magic]   # since start or the last "mark"
expect buff <unit> <Name> [absent] [stacks=n]
expect slot <unit> <slot> ready|cooldown|casting|channeling|sealed|unsealed | name=X | cooldown=n | rank=n
expect pos <unit> <pos> [r=50] | expect distance <unit> <pos> <n>
expect alive|dead <unit> | expect hp|mana <unit> <n>
expect stat <unit> ad|bonusad|ap|armor|mr|movespeed|attackspeed|maxhp|range|cdr|crit <n>
expect status <unit> CanMove|CanAttack|CanCast|Stunned|... on|off
```

`damage` counts the amount after mitigation (shields included); `raw` is before mitigation, `health` what reached health.

## Reading the log

`DMG a -> b: raw X -> Y type SOURCE [crit], shields took, hp [by script]`, `HEAL`, `HP` (health changed with no damage
or heal), `BUFF+ / BUFF~ / BUFF-`, `SHIELD*`, `SLOT` (state, cooldown, swaps, seals, ammo), `STATUS`, `STATS`,
`MISSILE#n`, `FX` (with `!! NO SUCH .troy` when the content has no such particle), `DASH`, `BLINK`, `SPAWN`, `DEATH`,
`EXCEPTION`. The summary compares each unit with its start and lists `STUCK` states, changed slots and leftover buffs.

## Smoke

`--smoke X` casts Q, W, E and R at a sensible target (with a second press when the slot stays ready, and the other form
of form swappers), auto attacks, dies, respawns and waits. It shows crashes and stuck states, not wrong numbers.
A `REFUSED` or `queued` there is a hint to read the log, not a bug by itself (a resource or condition may be missing).
`--smoke-all` also writes `smoke-all.txt` and one log per champion in `--out`: `exc` counts exceptions, `err` distinct
error lines.

## Examples

Annie Q then R:

```
champion Annie
enemy e1 Garen at=500,0 hp=10000
cast q e1
wait 1
mark
cast r e1
wait 0.5
expect damage e1 >200 by=InfernalGuardian
expect slot me r name=InfernalGuardianGuide
```

Janna E on an ally who then takes damage:

```
champion Janna
ally a1 Ashe at=-300,0
enemy e1 Garen at=500,0
cast e a1
wait 0.5
expect buff a1 EyeOfTheStorm
damage a1 300 magic from=e1
wait 0.5
expect damage a1 0 health
```

Lee Sin Q and recast:

```
champion LeeSin
enemy e1 Garen at=600,0 hp=10000
cast q e1
wait 1
expect slot me q name=BlindMonkQTwo
recast q
wait idle
expect distance me e1 <200
expect slot me q cooldown
```

## Limits

- Nothing visual: animations, sounds, HUD icons and tooltips, indicators, or whether a particle looks right.
- No client behaviour: key presses, smartcast, charge release, client side prediction or missile drawing.
- Damage blocked by invulnerability leaves no `DMG` line. The script named on a line is the nearest one on the call
  stack; engine code (auto attacks, timers) shows none.
- Ally and enemy champions are dummies, not players. Turrets are lab-spawned outer turrets that can be
  attacked and damaged (`invulnerable` for a protected one); they have no lane rules, and their health is not the map's.
- Random is seeded per run; a change that adds a roll shifts later rolls.
