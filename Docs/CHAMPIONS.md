# Champions

This file tracks champion 'readyness' and if they have any custom abilities.

## Basics overview and Rules

- No champion ability may have a cooldown above 60 seconds at any rank, passives included. Items and summoner spells are not affected.
- The base is patch 4.20, but we may have custom abilities or abilities from future patches.
- [CUSTOM] is intended. Never "correct" it.
- [DONE] means that the user played the champion and it behaves as they expect.
- [DISABLED] mean the champion should be burned off in the Launcher and cannot be selected by the random bots or the player.
- Code names are the folder names. Scripts are in (Server/Content/Chronobreak-Scripts/Characters/<code name>`, data is in (Server/Content/GameClient/DATA/Characters/<code name>`.

## Champions A to Z

### Aatrox - (Aatrox) [DONE] [CUSTOM]
- Passive [CUSTOM]: Ready every 60 seconds. While he revives he can walk, passes through units, and cannot be hurt or targeted.
- R [CUSTOM]: Applis fear in area, where minions and jungle camps flee from him. Aatrox also grows 25% (looks only, his hitbox stays the same).
- Bot hints: Q (`GapClose | Engage | HardCC`, `BotShot` ground leap, refuses below 28% HP or into untanked turret, reports damage), W/W2 (`Stance`, no blind recast), E (`Poke | SoftCC`), R (`Engage | Steroid`, reports damage); `CharScriptAatrox` Level-3 guide (`Fighter`, skill max E→Q→W, offense E→Q→R).

### Ahri - (Ahri) [DONE]

### Akali - (Akali) [DONE]

### Alistar - (Alistar) [DONE]

### Amumu - (Amumu) [DONE] [CUSTOM] 
- Q has 2 charges.

### Anivia - (Anivia) [DONE]

### Annie - (Annie) [DONE]

### Ashe - (Ashe) [CUSTOM] [DONE]

### Azir - (Azir) [DONE] [CUSTOM]
- Reworked his W to be an automous servant.
- Bot hints: `CharScriptAzir` guide (`Mage`, skill max W→Q→E unlocking W at lvl 1, offense W→Q→R, `BotDesiredStep` keeps Azir within 850u servant leash and near ruins/Sun Disc; bots auto-raise Sun Disc in 625u range); Q (`Poke | SoftCC | WaveClear | Escape`, aggressive servant reposition in 800u or Q+E escape prep), W (`Poke | WaveClear`, 650u effective reach, avoids enemy turret crumble range on minions), E (`Escape | GapClose | Shield`, 1100u escape-only dash to safest servant), R (`HardCC | Peel | Engage`, 350u reactive peel / multi-target wall); `BotDamage` on Q/W/E/R.

### Blitzcrank (Blitz) - (Blitzcrank) [DONE]

### Brand - (Brand) [DONE]

### Braum - (Braum) [DISABLED]

### Caitlyn (Cait) - (Caitlyn) [DONE]

### Cassiopeia (Cass) - (Cassiopeia) [DONE]

### Cho'Gath (Cho) - (Chogath) [DONE]

### Corki - (Corki) [DONE]

### Darius - (Darius) [DISABLED]

### Diana - (Diana) [DONE]

### Dr. Mundo (Mundo) - (DrMundo) [DONE] [CUSTOM]
- R do not consume health on cast

### Draven - (Draven) [DONE] [CUSTOM] 
- Passive [CUSTOM]: Uses the older Wicked Blades by default. 
The 4.20 passive is kept as (DRAVEN_PASSIVE) in (GameInfo.json`.

### Elise - (Elise) [DISABLED]

### Evelynn (Eve) - (Evelynn) [DONE]

### Ezreal (EZ) - (Ezreal)  [DONE]

### Fiddlesticks (Fiddle) - (FiddleSticks) [DONE]

### Fiora - (Fiora) [DONE]

### Fizz - (Fizz) [DONE]

### Galio - (Galio) [DONE]

### Gangplank (GP) - (Gangplank) [DONE]

### Garen - (Garen) [DONE] [CUSTOM]
- Passive [CUSTOM]: From level 1, only enemy champions, towers, Dragon and Baron interrupt the regeneration. Lane minions and normal jungle camps never do.
- R [CUSTOM]: Deals 3% more total damage (missing health part included, before magic resist) for each champion kill the target has this game, up to 30% at 10 kills. The kills do not reset when they die. 3% and 30% are starting values, to balance after testing.

### Gnar - (Gnar) [DISABLED]

### Gragas - (Gragas) [DONE]

### Graves - (Graves) [DONE]

### Hecarim (Heca) - (Hecarim) [DISABLED]

### Heimerdinger (Heimer, Donger) - (Heimerdinger) [DONE]

### Irelia - (Irelia) [DONE]

### Janna - (Janna) [DONE]

### Jarvan IV (J4) - (JarvanIV) [DONE]

### Jax - (Jax) [DONE]

### Jayce - (Jayce) [DISABLED]

### Jinx - (Jinx) [DONE]

### Kalista - (Kalista) [DISABLED]

### Karma - (Karma) [DONE]

### Karthus - (Karthus) [DONE]

### Kassadin (Kass) - (Kassadin) [DONE]

### Katarina (Kata) - (Katarina) [DONE]

### Kayle - (Kayle) [DONE]

### Kennen - (Kennen) [DONE]

### Kha'Zix (K6) - (Khazix) [DISABLED]

### Kog'Maw (Kog) - (KogMaw)  [DONE]

### LeBlanc (LB) - (Leblanc) [DONE]

### Lee Sin (Lee) - (LeeSin) [DONE]

### Leona - (Leona) [DONE]

### Lissandra (Liss) - (Lissandra) [DISABLED]

### Lucian - (Lucian) [DISABLED]

### Lulu - (Lulu) [DISABLED]

### Lux - (Lux) [DONE]

### Malphite (Malph) - (Malphite) [DONE]

### Malzahar (Malz) - (Malzahar) [DONE] 

### Maokai (Mao) - (Maokai) [DONE]

### Master Yi (Yi) - (MasterYi) [DONE]

### Miss Fortune (MF) - (MissFortune) [DONE]

### Mordekaiser (Morde) - (Mordekaiser) [DONE] [CUSTOM] 
- W [CUSTOM] (Creeping Death, rankable passive, sealed slot): Active once W rank >= 1. 3 hits/casts on enemy champions or large/epic monsters trigger the 4s shard storm (hits refresh it; W icon shows stacks). Deals `24/38/52/66/80 (+0.2 AP)` magic damage/s in 350 range and grants `4/5/6/7/8%` move speed. No active cast, no HP cost, no Armor/MR, does not feed Iron Man. (Built in `Game-Sandbox`, awaiting user test.)
- Bot hints: every ability says what it is for (`BotIntent`). Moving the ghost (R recast) counts as an order, so bots expect no damage from it.

### Morgana (Morg) - (Morgana) [DONE]

### Nami - (Nami) 
- Champion works, but needs fixing on her visuals. Enemies hit by the Q doesn't go into the air "in a bubble". W doesn't bounce visually. Missing orbs of E. Ultimate doesn't visually bring enemies to the air.

### Nasus - (Nasus) [DONE]

### Nautilus (Naut) - (Nautilus) [DISABLED]

### Nidalee (Nida) - (Nidalee) [DONE]

### Nocturne (Noct) - (Nocturne) [DONE]

### Nunu - (Nunu) [DONE]

### Olaf - (Olaf) [DONE] [CUSTOM]
- Q [CUSTOM]: The axe stays on the ground. Press Q again for free: it shakes for 1 second, then flies back and deals 50% damage on the way. Touching it picks it up, even while it shakes.
- R [CUSTOM]: Lightning hits up to 3 nearby enemies, 6 times.

### Orianna (Ori) - (Orianna) [DONE]

### Pantheon (Panth) - (Pantheon) [DONE] [CUSTOM]
- R [CUSTOM]: Global. After the 2 second preparation he jumps and lands about half a second later.
- Passive: Blocks the missile of a tower, not the laser of inhibitor and nexus towers. "Blocked!" shows when it does.

### Poppy - (Poppy) [DONE]

### Quinn - (Quinn) [DISABLED]

### Rammus - (Rammus) [DONE]

### Renekton (Croc) - (Renekton) 
- Visual effects across all abilities are not looking correct, broken, or missing

### Rengar - (Rengar) [DISABLED]

### Riven - (Riven) [DONE]

### Rumble - (Rumble) [DONE]

### Ryze - (Ryze) [CUSTOM] [DONE]
- Fixed in `Game-Sandbox` (awaiting user test): Q (Overload) base damage reverted to pre-4.19 values (`60/85/110/135/160`), R (Desperate Power) rank 1 cooldown lowered from `70s` to `60s` to match the 60s cap rule, E (`SpellFluxMissile`) bounce state tracked per missile with `RyzeMark` following Ryze and cleaned up on missile end, and `ArcaneMastery.OnUpdateActions` tooltip updates throttled to 1s.
- Combo rework [CUSTOM] (built in `Game-Sandbox`, awaiting user test):
  - **Passive / Runes (`RyzeRuneCharge`):** Casting W or E on any enemy (champions, minions, monsters) grants 1 Rune stack (max 2, 4s) and resets Q's cooldown. Casting Q consumes all stacks; at 2 stacks, grants `RyzeRuneHaste` (`+25%` move speed for 2s).
  - **Flux Mark (`RyzeFluxMark`):** Separate consumable 5s mark applied by E alongside the existing `SpellFlux` MR shred buff. Q consumes the mark for `+30%` bonus magic damage; W consumes the mark for `+0.5s` root duration. MR shred remains for the full 5s.
  - **E / R Overdrive:** E missile speed increased `1000 → 1300`. Bounces `5` times normally and `7` times during R. During R, Q's splash spreads `SpellFlux` MR shred and `RyzeFluxMark` to nearby enemies.
  - Client tooltips patched via `ChampionClientFiles.RyzeText`.

### Sejuani (Sej) - (Sejuani) [DONE]

### Shaco - (Shaco) [DONE]

### Shen - (Shen) [DONE]

### Shyvana (Shyv) - (Shyvana) [CUSTOM] [DONE]
- Human is the fast, single target fighter, and attack speed items only help there. Dragon is the slow, tough teamfight form with area attacks. The attack speed cap is what keeps both forms useful all game.
- R (Dragon's Descent) [CUSTOM]: Swaps form at any time, 3 second cooldown. Learned for free at level 1, then ranked at 11 and 16. No dash or damage. She keeps her health percentage. Dying returns her to human.

### Singed - (Singed) [DONE]

### Sion - (Sion) [DISABLED]

### Sivir - (Sivir) [DONE]

### Skarner - (Skarner) [DONE]

### Sona - (Sona) [DONE]

### Soraka (Raka) - (Soraka) [DONE]

### Swain - (Swain) [DONE]

### Syndra - (Syndra) [DISABLED]

### Talon - (Talon) [DONE]

### Taric - (Taric) [DONE]

### Teemo - (Teemo) [DONE]

### Thresh - (Thresh) [DISABLED]

### Tristana (Trist) - (Tristana) [DONE]

### Trundle - (Trundle) [DONE]

### Tryndamere (Trynd) - (Tryndamere) [DONE]

### Twisted Fate (TF) - (TwistedFate) [CUSTOM] [DONE]
- Bots pick a card by situation (Red for waves, Blue on low mana, Gold otherwise). Blue on low mana is not proven: S12 still fails.
- R [CUSTOM]: Global, he can teleport anywhere on the map.
- Bot hints: W (`BotCard` selects Gold for fights, Red for 3+ minions, Blue for low mana; recast hints on lock spells), R1 (`Vision | Relocate`, never reactive defence), R2 (`Relocate | Engage`, macro roam flank); `CharScriptTwistedFate` Level-3 guide (skill max Q→W→E, offense W→Q).

### Twitch - (Twitch) [DONE]

### Udyr - (Udyr) 
- Udyr is working as intended, but his skin index 3 (spirit guardian) needs attention. His basic neutral stance doesn't exist currently (he spawn with the bear form, instead of the neutral one). When Udyr revives, the stance should be cleared properly. Not all sounds are playing correctly and missing. The flames of the R are also missing

### Urgot - (Urgot) [CUSTOM] [DONE]
- W (Terror Capacitor) [CUSTOM]: The shield and the slow on his attacks and Q, plus a minigun (Corki's E visual) for 7 seconds.
- R [CUSTOM]: Replaces the position swap with a harpoon that explodes the enemy upon falling below a certain health point and triggers fear around.

### Varus - (Varus) [DISABLED]

### Vayne - (Vayne) [DONE]

### Veigar - (Veigar) [DONE]

### Vel'Koz (Vel) - (Velkoz) [DISABLED]

### Vi - (Vi) [DISABLED]

### Viktor - (Viktor) 

### Vladimir (Vlad) - (Vladimir) 

### Volibear (Voli) - (Volibear) 

### Warwick (WW) - (Warwick) [CUSTOM] [DONE]
- E (Blood Scent) [CUSTOM]: Passive, always on. Senses enemy champions at 50% health or less are revealed to his whole team, anywhere on the map. Stealthed champions stay hidden.
- R (Infinite Duress) [CUSTOM]: Range is 700 + 2 for each point of move speed above 345, up to 1400 (at 695 move speed). The target must be visible.

### Wukong (Monkey King) - (MonkeyKing) 

### Xerath - (Xerath) 

### Xin Zhao (Xin) - (XinZhao) 

### Yasuo - (Yasuo) [DISABLED]

### Yorick - (Yorick) 

### Zac - (Zac) [DISABLED]

### Zed - (Zed) 

### Ziggs - (Ziggs) [DISABLED]

### Zilean (Zil) - (Zilean) 

### Zyra - (Zyra) [DISABLED]
