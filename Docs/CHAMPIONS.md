# Champions

The one file for tracking champions.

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

### Ahri - (Ahri) [DONE]

### Akali - (Akali) [DONE]

### Alistar - (Alistar) [DONE]

### Amumu - (Amumu) [DONE] [CUSTOM] 
- Q has 2 charges.

### Anivia - (Anivia) [DONE]

### Annie - (Annie) [DONE]

### Ashe - (Ashe) [CUSTOM] [DONE]

### Azir - (Azir) [DISABLED]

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

### Ryze - (Ryze) [DONE]

### Sejuani (Sej) - (Sejuani) [DONE]

### Shaco - (Shaco) [DONE]

### Shen - (Shen) [DONE]

### Shyvana (Shyv) - (Shyvana) [CUSTOM] [DONE]
- Needs testing
- Human is the fast, single target fighter, and attack speed items only help there. Dragon is the slow, tough teamfight form with area attacks. The attack speed cap is what keeps both forms useful all game.
- R (Dragon's Descent) [CUSTOM]: Swaps form at any time, 3 second cooldown. Learned for free at level 1, then ranked at 11 and 16. No dash or damage. She keeps her health percentage. Dying returns her to human.

  | R rank 1/2/3 | Human | Dragon |
  | --- | --- | --- |
  | Attack speed | +15/25/35% | never more than 1 per second, whatever her items |
  | Attack range | 125 | 300/350/400 |
  | Move speed | normal | 30/15/0 slower |
  | Bonus health | none | 100/250/400 |
  | Attack splash | none | 60/80/100% of her attack damage, within 150/175/200 of the target |
  | Size (looks only) | normal | 64/75/86% of the Map 11 Dragon |

- The splash is physical, with no on-hit effects or E mark. The Dragon's Q cleave reaches as far as her attacks.
- Fury [CUSTOM]: removed, with its bar.
- Passive: 5/10/15/20 armor and magic resist at levels 1/6/11/16, doubled in Dragon form.
- Both forms count as melee (`IsMelee`), so Hydra and Tiamat work in both. Do not turn the Dragon into a ranged champion.
- Dragon form uses the Map 11 Dragon's model (`SRU_Dragon`) for all six skins. She hovers (`FlyingIdle`) and every attack is the Dragon's `Spell1` with its fireball (`DragonFireBall2`): the hit, splash and on-hit effects land with the fireball, 0.34 s after the release. She still counts as melee.
- The Dragon's model has no emotes or recall, so its other clips stand in: taunt `idle_aggro7_BASE`, laugh `idle_al2ag_BASE`, joke `idle_alert3_BASE`, dance `Spell2` (takeoff), recall `landing`. Do not use `Spawn_BASE`: it flies the body far from where she stands. Not checked: sounds in Dragon form.
- The model change waits for the new size to reach the client, or she flashes up at full Dragon size. Forms are sent again whenever a champion enters vision (`ObjAIBase.ActiveForms`), as the client forgets them.
- The cap is `AttackSpeedMultiplier.MaxTotal`. The client tooltips of her passive and R are updated.

### Singed - (Singed) [DONE]

### Sion - (Sion) 
- Multiple visual bugs across his abilities
- Q is not working properly

### Sivir - (Sivir) [DONE]

### Skarner - (Skarner) [DONE]

### Sona - (Sona) [DONE]

### Soraka (Raka) - (Soraka) [DONE]

### Swain - (Swain) [DONE]

### Syndra - (Syndra) 
- Q and R work.
- W and E still have small visual bugs and probably need mechanic adjustments. Later.

### Talon - (Talon) [DONE]

### Taric - (Taric) [DONE]

### Teemo - (Teemo) [DONE]

### Thresh - (Thresh) [DISABLED]

### Tristana (Trist) - (Tristana) [DONE]

### Trundle - (Trundle) [DONE]

### Tryndamere (Trynd) - (Tryndamere) [DONE]

### Twisted Fate (TF) - (TwistedFate) [CUSTOM] [DONE]
- R [CUSTOM]: Global, he can teleport anywhere on the map.

### Twitch - (Twitch) [DONE]

### Udyr - (Udyr) 
- Udyr is working as intended, but his skin index 3 (spirit guardian) needs attention. His basic neutral stance doesn't exist currently (he spawn with the bear form, instead of the neutral one). When Udyr revives, the stance should be cleared properly. Not all sounds are playing correctly and missing. The flames of the R are also missing

### Urgot - (Urgot) [CUSTOM] [DONE]
- W (Terror Capacitor) [CUSTOM]: The shield and the slow on his attacks and Q, plus a minigun (Corki's E visual) for 7 seconds.
  - Aimed at the cursor. The direction stays locked while he moves and turns, so he can shoot behind himself while he escapes. 600 range, same cone as Corki's E.
  - 20/30/40/50/60 (+30% bonus AD) physical damage per second, and W's slow. No armor shred, his E does that.
  - It keeps firing if the shield breaks. Dying ends it.
- R [CUSTOM]: Replaces the position swap. Cooldown 60 seconds.
  1. Rumble's harpoon in a line, 1400 range. Ignores minions and camps, stops at the first enemy champion.
  2. Hit: 125/225/325 (+50% bonus AD) physical damage, and a mark for 5 seconds (orange rings).
  3. A marked champion at 20/25/30% health or less is executed. Ally damage counts, and Urgot gets the kill. What prevents death (Tryndamere's R) still does.
  4. When a marked champion dies, for any reason, enemies within 450 take 150/250/350 (+50% bonus AD) physical damage and are feared for 1.5 seconds. Dragon and Baron are not feared.
  - Known: the explosion looks about half as wide as the area it hits.
  - The harpoon is Rumble's own missile spell (`RumbleGrenadeMissile` in an extra slot). Effects of another champion only show when sent with that champion's package: `UrgotKit.BorrowedFx` and `Spell.PackageHashOverride`.
- The client tooltips of W and R are updated. R is now called Hyper-Kinetic Harpoon.

### Varus - (Varus) [DISABLED]

### Vayne - (Vayne) [DONE]

### Veigar - (Veigar) [DONE]

### Vel'Koz (Vel) - (Velkoz) 
- His W is bugged, the charges are not being consumed by the client. The 'pre-cast' area of effect also appears on the wrong position.
- His E lacks a projectile
- The R is not following the mouse. THe laser beam vfx is also missing
- I also see console errors due to the E.

### Vi - (Vi) [DISABLED]

### Viktor - (Viktor) 

### Vladimir (Vlad) - (Vladimir) 

### Volibear (Voli) - (Volibear) 

### Warwick (WW) - (Warwick) [CUSTOM] [DONE]
- E (Blood Scent) [CUSTOM]: Passive, always on once E has a rank (sealed slot, like Mordekaiser's W).
  - Sense: enemy champions at 50% health or less are revealed to his whole team, anywhere on the map. Stealthed champions stay hidden. The revealed enemy sees the mark on themselves.
  - Speed: 20/25/30/35/40% move speed while he faces a revealed enemy, at any distance. It stops when he turns away.
- R (Infinite Duress) [CUSTOM]: Range is 700 + 2 for each point of move speed above 345, up to 1400 (at 695 move speed). The target must be visible.
  - The range is per champion (`SpellSlotData.CastRangeOverride`) and is sent to the client.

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
