# Champions

The one file for understanding our champions and tracking the work on them. Humans and AI agents both read and edit it.

## Basics

- **No ability has a cooldown above 60 seconds**, at any rank, passives included. This wins over every 4.20 value. Items and summoner spells are not affected.
- **The base is patch 4.20.** A skill that is not mentioned is meant to work as it did in 4.20.
- **`[CUSTOM]` is intended.** Never "correct" it back to 4.20.
- **Only the user gives `[DONE]`**, after playing the champion. Tests without the game client check damage, cooldowns and crashes. They cannot show whether animations, projectiles and effects look right.
- **After changing a champion, update the entry here.** A changed `[DONE]` champion goes back to `[TEST]`.
- **Code names** are the folder names. Scripts are in `Server/Content/Chronobreak-Scripts/Characters/<code name>`, data is in `Server/Content/GameClient/DATA/Characters/<code name>`.

| Tag | Meaning |
| --- | --- |
| `[DONE]` | Played and approved by the user |
| `[TEST]` | Worked on, waiting for the user's play-test |
| `[FIX]` | The user found a bug that is still open |
| `[TODO]` | Playable, but not worked through yet |
| `[DISABLED]` | Turned off in the Launcher, nothing works yet |
| `[CUSTOM]` | Different from 4.20 on purpose |

**Lines in an entry:** **Open** is a known gap, **Test** is what to look at in a play-test, **Decide** is a question for the user. Keep entries short: no line numbers, commit lists or test logs.

**True for many champions**
- Most `[TODO]` champions have abilities that ignore spell shields (Sivir E, Nocturne W, Banshee's Veil).
- Skillshots with a wind-up, such as Ezreal Q, stop the caster for about 0.25 s.
- Casting during your own dash can stop the dash. Champions marked `[TEST]` or `[DONE]` have this handled where it mattered.

## Champions A to Z

### Aatrox · `Aatrox` [DONE] [CUSTOM]
Melee fighter who pays health for his abilities and stores it in his Blood Well. He dives in with Q, sticks to people with attacks, and revives when the well is ready.
- **Passive [CUSTOM]:** Ready every 60 seconds. While he revives he can walk, passes through units, and cannot be hurt or targeted.
- **R [CUSTOM]:** Minions and jungle camps flee from him, and he grows 25% (looks only, his hitbox stays the same).

### Ahri · `Ahri` [TEST]
Mobile mage who catches people with Charm, then bursts them with an orb that hits on the way out and back. Three quick dashes let her chase or escape.
- **Open:** W has no flames circling her before they fly.
- **Test:** R three times in a row. Charmed enemies walk to her and stop when it ends. The orb hurts both ways and returns to her body if she dies.

### Akali · `Akali` [TEST]
Melee assassin who marks a target with Q, dashes to it with R charges, and hides in her shroud.
- **Open:** Setting off the Q mark with E uses the current Q rank, not the rank it was thrown with.
- **Test:** Press R, then E or Q at once: the dash finishes and both hit. Look at the R dash animation and trail. Click away during R: she walks off without attacking.

### Alistar · `Alistar` [TEST]
Tank support who knocks people away with W and up with Q, heals allies with E, and becomes very hard to kill with R.
- **Test:** W then Q, both quickly and slowly: both hit every time. Press E while charging: the headbutt still lands.

### Amumu · `Amumu` [TEST]
Tank who flies to enemies with his bandage and roots a whole team with R.
- **Open:** Two Amumus stack their passive on one target. The 4.20 rule is not confirmed.
- **Test:** Press R while flying with Q: he arrives and R hits. Throw Q over a ward at a champion. Look at the bandage and dash animation.

### Anivia · `Anivia` [TEST]
Slow control mage who stuns with an ice orb, blocks paths with a wall, and fills an area with a storm. She becomes an egg instead of dying.
- **Test:** The egg comes back every 60 seconds. The ice wall is visible and blocks the way. R stops when pressed again or when she is silenced.

### Annie · `Annie` [TEST]
Burst mage who stuns with every fifth spell and summons her bear Tibbers.
- **Decide:** Tibbers dies when Annie dies. Keep it?
- **Test:** Four spells, then Q, W or R stuns, and the count starts again. Tibbers loses health normally. Press R again to send him to a target.

### Ashe · `Ashe` [TEST]
Ranged marksman who slows with every attack and starts fights with a long-range stun arrow.
- **Open:** A Frost Shot fired with too little mana still slows once.
- **Test:** Q slows and costs mana per attack. W hits each enemy once. R stuns longer the farther it flies.

### Azir · `Azir` [TODO]
Ranged mage who fights through sand soldiers: he places them with W, moves them with Q, dashes to them with E, and pushes enemies back with a wall of them.
- **Passive:** He can raise a Sun Disc turret on the ruins of a destroyed turret.
- **Open:** The Sun Disc appears at once, with no channel. W near an enemy turret always spends the soldier on the turret. Dashes may get through the R wall.

### Blitzcrank (Blitz) · `Blitzcrank` [TODO]
Tank support built around one skill: his Q hook pulls an enemy to him. E then knocks them up and R silences.
- **Open:** E can be wasted on a ward.

### Brand · `Brand` [TEST]
Fire mage. Every spell burns the target, and each spell does something extra to a burning enemy.
- **Open:** If crowd control interrupts Q, the mana and cooldown are still spent.
- **Test:** Q on a burning target stuns. One spell burns four times. R jumps between nearby enemies.

### Braum · `Braum` [DISABLED]
Shield-carrying tank support who protects the allies behind him. Nothing is built yet.
- **Passive:** His hits mark enemies, and allies can finish the four marks to stun.
- **Hard parts:** E must block projectiles in front of him. W jumps to an ally.

### Caitlyn (Cait) · `Caitlyn` [TEST]
Long-range marksman with traps, a net that pushes her back, and a sniper shot that finishes fleeing champions.
- **R:** Another enemy champion can step in and take the bullet.
- **Test:** Already played on 2026-12-25, and you were satisfied. Change to `[DONE]` if you agree.

### Cassiopeia (Cass) · `Cassiopeia` [TODO]
Damage-over-time mage who poisons with Q and W, then bites poisoned targets again and again with E. R turns enemies who face her to stone.
- **Passive:** She collects stacks through the game that make her abilities stronger.

### Cho'Gath (Cho) · `Chogath` [TODO]
Monster tank who knocks up, silences, and eats enemies with R to grow larger for good.
- **R:** Each kill adds a stack of health and size, up to 6. He loses about half of them when he dies.
- **Open:** The R marker appears on killable enemies even when they should be hidden.

### Corki · `Corki` [TODO]
Flying marksman with a lot of magic damage: bombs, a burning dash, a gun that shreds armor, and stored rockets.
- **R:** Stores up to 7 rockets, and every third one is bigger.
- **Open:** E hits everything in the half circle in front of him instead of a narrow cone. R does not show the number of rockets or the big one.

### Darius · `Darius` [DISABLED]
Melee brawler who makes enemies bleed, pulls them in, and executes them. Nothing is built yet.
- **Hard parts:** Bleed stacks up to five. R deals more damage per stack and can be used again after a kill.

### Diana · `Diana` [TEST]
Melee magic assassin. Her curved Q marks an enemy with moonlight, and R dashes to a target; if it was marked, R is ready again at once.
- **Decide:** The W orbs are cast with Diana herself as the target, which was your change. Is it `[CUSTOM]`?
- **Open:** Q pressed during the R dash stops the dash early, but the R damage still lands.
- **Test:** The shape of the Q crescent. Three orbs circle her with W. Q, E and R do nothing to a target with a spell shield.

### Dr. Mundo (Mundo) · `DrMundo` [TODO]
Tough fighter who pays health instead of mana, throws cleavers that slow, and heals a huge amount with R.
- **Open:** Q flies a little short (975 instead of 1050). Turning W on gives one free hit.

### Draven · `Draven` [DONE] [CUSTOM]
Ranged marksman who throws spinning axes and must catch them to keep his bonus damage.
- **Passive [CUSTOM]:** Uses the older Wicked Blades by default: critical hits and spinning axes make enemies bleed. The 4.20 passive is also built; `DRAVEN_PASSIVE` in `GameInfo.json` chooses.
- **Open:** R turns around at once when it hits a champion, instead of slowing down first.

### Elise · `Elise` [DISABLED]
Jungle mage who switches between human and spider form. Nothing is built yet.
- **Hard parts:** Two sets of abilities with separate cooldowns, small spiders that follow her, and a spider move that lifts her out of reach.

### Evelynn (Eve) · `Evelynn` [TODO]
Stealth assassin who is invisible outside fights, throws many small spikes, and takes part of a group's health with R.
- **Open:** Only nearby champions reveal her: turrets and Vision Wards do not. R has no effect on screen and happens at once.

### Ezreal (EZ) · `Ezreal` [FIX]
Ranged skillshot marksman who shoots from far away and blinks out of danger. Q hits lower all his cooldowns.
- **Q [FIX]:** The cast animation plays twice and two projectiles appear.
- **Test:** The passive adds 10% attack speed per spell hit, up to 50%. E into a wall leaves him on open ground.

### Fiddlesticks (Fiddle) · `FiddleSticks` [TODO]
Scarecrow mage who fears, drains life while standing still, and jumps into a fight inside a storm of crows.
- **Open:** W heals from damage before magic resist, so he heals too much. Casting E again while it still bounces mixes up the bounces. R hits 11 times instead of 10.

### Fiora · `Fiora` [TEST]
Melee duelist who lunges twice, parries an attack with W, and strikes everyone around her target with R. This is the version before her 2015 rework.
- **Open:** Q can miss a target that moves far during the dash. E gains speed when the attack starts, not when it hits. R can end early if its main target cannot be targeted.
- **Decide:** R bonus attack damage ratio is 0.75. Our old plan said 0.9, Riot's 4.20 data says 1.2.
- **Test:** The R strikes and where she ends up. W does not block turrets.

### Fizz · `Fizz` [TEST]
Slippery melee assassin who hops out of reach with E and throws a fish that brings up a shark.
- **Test:** Q goes through an enemy. E, then E again to hop. R on an enemy and on empty ground.

### Galio · `Galio` [TEST]
Magic-resistant tank whose resistance also gives him ability power. He jumps into a fight and taunts everyone with R.
- **Open:** A spell shield blocks the R taunt, but not the final blast.
- **Test:** E leaves a wind path that speeds up allies. R frees the enemies when it ends or is interrupted. W on an ally heals Galio when they take damage.

### Gangplank (GP) · `Gangplank` [TEST]
Pirate fighter with a pistol shot that earns gold, a heal that removes crowd control, and cannon fire anywhere on the map. This is the version before his barrels.
- **Test:** Last-hit with Q for extra gold. W while stunned frees and heals him. R on a fight.

### Garen · `Garen` [TEST]
Simple and tough: silence with Q, spin with E, and execute wounded champions with R. He heals quickly outside fights.
- **Open:** E ignores spell shields, as in Riot's own script.
- **Test:** Q hits harder with each rank and silences. E spins six times, can be cancelled, and he can attack right after.

### Gnar · `Gnar` [DISABLED]
Small ranged hopper who turns into a huge melee monster when his rage is full. Nothing is built yet.
- **Hard parts:** Two forms with different abilities, a rage bar that changes him by itself, and a boomerang he can catch.

### Gragas · `Gragas` [TODO]
Tanky mage who rolls exploding barrels, body-slams, and throws everyone apart with R.
- **Q:** The barrel gets stronger while it sits. Press Q again to blow it up.
- **Open:** Q can go wrong if he dies or presses it again while the barrel is still flying.

### Graves · `Graves` [TEST]
Short-range marksman with a shotgun blast, a smoke cloud that blinds, and a dash. This is the version before his reload rework.
- **Decide:** R goes through minions and stops at the first champion, as in Riot's script. Our old plan expected otherwise.
- **Test:** The smoke canister flies and leaves a cloud. The R cone hits those behind the first champion. The passive gives up to 30 armor in a long fight.

### Hecarim (Heca) · `Hecarim` [DISABLED]
Horse-bodied fighter who hits harder the faster he moves. Nothing is built yet.
- **Hard parts:** Movement speed becomes attack damage, E knocks enemies back based on distance run, and R is a charge that makes enemies flee.

### Heimerdinger (Heimer, Donger) · `Heimerdinger` [TEST]
Inventor who controls an area with small turrets, rockets and a stun grenade.
- **R:** The next Q, W or E becomes a much bigger version.
- **Open:** Q with no turrets stored may still use up its short cooldown.
- **Test:** Three turrets attack what he attacks. E stuns in the middle and slows at the edge. Try R with each of Q, W and E.

### Irelia · `Irelia` [TODO]
Melee duelist who dashes between weak targets with Q and adds true damage to her attacks. This is the version before her blade rework.
- **E:** Stuns if the target has a higher share of health than she does, otherwise slows.
- **Open:** Q dashes to where the target was, not where it is. R heals from damage before armor, so it heals too much.

### Janna · `Janna` [TODO]
Protective support with a tornado, a shield, and a wind that pushes enemies away and heals allies.
- **Open:** Her shield does not absorb true damage.

### Jarvan IV (J4) · `JarvanIV` [TEST]
Fighter who plants a flag with E and pulls himself to it with Q, knocking up everyone on the way. R traps enemies in a ring of rock.
- **Open:** He cannot use any ability during the R leap. If a spell shield blocks the Q damage, the knock-up still lands.
- **Test:** Press R and spam Q in the air: the ring still forms around the target.

### Jax · `Jax` [TEST]
Melee duelist who leaps on people, dodges attacks with E, and grows stronger the longer he fights.
- **Open:** E also dodges turret shots.
- **Test:** The jump looks right when E is pressed in the air. E again after a second stuns for free. An interrupted leap deals no damage.

### Jayce · `Jayce` [DISABLED]
Switches between a ranged cannon and a melee hammer. Nothing is built yet.
- **Hard parts:** Two full sets of abilities, and the cannon shot gets stronger when it passes through his gate.

### Jinx · `Jinx` [TEST]
Marksman who swaps between a fast minigun and long-range rockets, and speeds up after kills. R is a rocket across the whole map.
- **Test:** The minigun gains attack speed, also after dying with rockets on. W stops at the first enemy. A kill gives the speed boost.

### Kalista · `Kalista` [DISABLED]
Marksman who hops after every attack and rips out her spears for damage. Nothing is built yet.
- **Hard parts:** The hop during attacks, and a bond with one ally whom she can pull in and throw with R.

### Karma · `Karma` [TEST]
Support mage with a bolt, a tether and a shield. She has her R from level 1, and it strengthens the next ability.
- **Test:** R then Q leaves a circle that explodes. W roots if the enemy stays close and breaks if they leave. R then E shields nearby allies.

### Karthus · `Karthus` [TODO]
Mage who drops many small blasts, hurts everyone near him, and hits all enemy champions on the map with R.
- **Passive:** He keeps casting for 7 seconds after he dies.
- **Open:** The W wall disappears when he dies.

### Kassadin (Kass) · `Kassadin` [TODO]
Anti-mage assassin who blinks over and over with R. Each quick repeat hits harder and costs more mana.
- **Open:** Damage from spells can set off the extra damage of W, which is meant for attacks only.

### Katarina (Kata) · `Katarina` [TODO]
Melee assassin without mana. A kill or assist cuts her cooldowns, so she jumps from target to target. R is a spin of thrown daggers.
- **Open:** Casting Q again while the first is still bouncing mixes up the two.

### Kayle · `Kayle` [TEST]
Melee champion who fights at range while E is on, heals and speeds up allies, and makes someone invulnerable with R. This is the version before her 2019 rework.
- **Open:** R on an ally who is too far away makes her walk there, but she never casts. The cause is in the engine.
- **Test:** R on an ally in range. Five attacks lower a champion's armor by 15%, no more. E gives ranged attacks with splash.

### Kennen · `Kennen` [TEST]
Fast ranged ninja who marks enemies with each ability. Three marks stun, and R marks everyone around him.
- **Open:** A spell shield blocks only one bolt of R.
- **Test:** A second stun soon after the first is shorter. E stops when pressed again and he can attack. R follows him as he moves.

### Kha'Zix (K6) · `Khazix` [DISABLED]
Insect assassin who is strongest against isolated enemies. Nothing is built yet.
- **Hard parts:** He evolves one ability with each rank of R, which changes how it works and looks. R makes him invisible for a moment.

### Kog'Maw (Kog) · `KogMaw` [TEST]
Fragile long-range marksman who melts tanks with W and spits artillery with R.
- **Passive:** When he dies he walks for 4 seconds, then explodes.
- **Open:** A spell shield blocks the E hit, but standing in the slime still slows.
- **Test:** Death, walk, explosion, normal respawn. W gives range and damage. R costs more mana each time.

### LeBlanc (LB) · `Leblanc` [TEST]
Burst mage who dashes in with W and returns to where she started, chains people with E, and repeats her last ability with R.
- **Passive:** Below 40% health she turns invisible and leaves a clone, every 60 seconds.
- **Open:** She cannot use anything during the W dash (0.4 s at most).
- **Test:** Q in the middle of W: the dash finishes and hits. From the enemy side, nothing gives the clone away.

### Lee Sin (Lee) · `LeeSin` [TODO]
Fast melee fighter. Every basic ability has a second cast: find a target, then fly to it. R kicks an enemy into their own team.
- **In progress:** The user has their own changes to his effects on `sandbox`, not committed yet. Do not touch his files before those are in.
- **Open:** Both dashes (Q and W) go to where the target was, not where it is. His R can move Malphite during Malphite's R.

### Leona · `Leona` [TEST]
Tank support with a stun on almost everything: shield bash, a dash to the champion she hits, and a sunbeam from far away.
- **Open:** A rooted Leona still dashes with E, as in the original script.
- **Test:** Hit E and press R while flying: she arrives and R lands. R does nothing to a target with a spell shield.

### Lissandra (Liss) · `Lissandra` [DISABLED]
Ice mage who roots around her and freezes a target or herself with R. Nothing is built yet.
- **Hard parts:** E sends out a claw, and pressing it again moves her to it. R works differently on herself and on an enemy.

### Lucian · `Lucian` [DISABLED]
Marksman who fires two shots after each ability and dashes often. Nothing is built yet.
- **Hard parts:** The double shot, a dash that gets cheaper, and an R that he fires in one direction while walking.

### Lulu · `Lulu` [DISABLED]
Support who shields, speeds up and enlarges allies, or turns enemies into harmless animals. Nothing is built yet.
- **Hard parts:** Her companion Pix, who moves to other units and shoots, and different effects of W and E on allies and enemies.

### Lux · `Lux` [TEST]
Long-range mage who roots two enemies with Q, shields allies with W, and fires a huge laser with R.
- **Open:** A stun during the half-second R cast does not stop the beam.
- **Test:** W flies out and back and shields both ways. E travels, then goes off when pressed again or by itself. She stands still during R.

### Malphite (Malph) · `Malphite` [TEST]
Rock tank who steals movement speed, slows attack speed, and crashes into a group with R.
- **Decide:** R hits in a radius of 300, from Riot's script. The spell data says 270.
- **Test:** The passive shield returns after 10 seconds without damage. R still lands while someone tries to stun him.

### Malzahar (Malz) · `Malzahar` [TEST]
Mage with damage over time that jumps on when its target dies, small creatures, and an R that holds one enemy still.
- **Test:** E jumps from a dying minion to the next enemy. Every fourth ability summons a creature. R holds until it ends or he moves.

### Maokai (Mao) · `Maokai` [TEST]
Tree tank who throws himself at a target to root it, tosses saplings, and protects his team inside a storm.
- **Open:** A spell shield blocks the sapling's landing, but not its later explosion.
- **Test:** W reaches a target that walks away. R hurts when switched off, and then its cooldown starts. Die with R on: the button is normal after respawn.

### Master Yi (Yi) · `MasterYi` [TEST]
Fast sword fighter who vanishes and hits four enemies with Q, and cleans up fights with speed and true damage.
- **Passive:** Every fourth attack strikes twice.
- **Open:** If the Q target dies just as the dash starts, the cast is lost.
- **Test:** After Q he appears next to the target. E adds true damage.

### Miss Fortune (MF) · `MissFortune` [TODO]
Marksman with a shot that bounces to a second target, a slowing rain, and a wide barrage with R.
- **Open:** The second target of Q is chosen loosely. A second E replaces the first one.

### Mordekaiser (Morde) · `Mordekaiser` [TEST]
Armored fighter without mana. His damage gives him a shield, and a champion who dies under his R fights for him as a ghost. This is the version before his 2015 rework.
- **Open:** The ghost does not get the stronger stats it had in 4.20. The numbers could not be confirmed.
- **Decide:** Q uses total attack damage, while Riot's 4.20 data says bonus. The damaging aura on his R ghost was removed. Keep both?
- **Test:** The ghost rises, and R or Alt + right-click controls it.

### Morgana (Morg) · `Morgana` [TEST]
Mage support with a very long root, a shield that blocks magic and crowd control, and chains that stun those who stay close.
- **Decide:** The R chains break at a distance of 625. Our old plan said 1050.
- **Test:** R stuns those who stay and lets go of those who run. E on an ally stops stuns. W hurts wounded enemies more.

### Nami · `Nami` [TEST]
Mermaid support with a stun bubble, a stream that heals and hurts in turn, and a tidal wave.
- **Test:** The Q bubble stuns. W hits or heals each unit once. E helps an ally's attacks. Look for missing effects on Q, W, R and the passive.

### Nasus · `Nasus` [TEST]
Tank who grows endlessly: every kill with Q makes Q stronger for good.
- **Open:** A critical hit also multiplies the Q stack bonus. Not confirmed for 4.20. R does not use up spell shields.
- **Decide:** Bots get a helper that uses Q on its own for last hits. Keep it?
- **Test:** Q stacks grow. E under a group of minions. R makes him bigger and drains those nearby.

### Nautilus (Naut) · `Nautilus` [DISABLED]
Heavy tank who pulls himself and an enemy together with an anchor and roots with his attacks. Nothing is built yet.
- **Hard parts:** The anchor also catches walls, and R is a wave under the ground that chases one target and knocks up everyone on the way.

### Nidalee (Nida) · `Nidalee` [TODO]
Throws long-range spears and heals as a human, then turns into a cougar to finish the hunted target. She has R from level 1.
- **Q (spear):** Hits harder the farther it flies.
- **Open:** Her passive speeds her up toward enemies she cannot see. The trap effect may stay on the ground. Cougar Q lacks its extra range.

### Nocturne (Noct) · `Nocturne` [TEST]
Nightmare assassin who darkens the whole map with R and flies to a target. E makes someone run away in fear.
- **Open:** A spell shield does not block the darkness of R. Not confirmed for 4.20.
- **Test:** W lets attacks through, blocks one spell, and then gives attack speed. After 2 seconds of E the enemy runs away.

### Nunu · `Nunu` [TEST]
Yeti rider who eats minions and monsters to heal, throws snowballs, and charges a huge blast while standing still. This is the version before his rework with Willump.
- **Test:** R does less damage when stopped early. Q on a minion heals. E slows.

### Olaf · `Olaf` [DONE] [CUSTOM]
Melee fighter who attacks faster the less health he has. He throws an axe to slow, runs people down, and ignores crowd control with R.
- **Q [CUSTOM]:** The axe stays on the ground. Press Q again for free: it shakes for 1 second, then flies back and deals 50% damage on the way. Touching it picks it up, even while it shakes.
- **E [CUSTOM]:** Lightning strikes the target along with the true damage.
- **R [CUSTOM]:** Lightning hits up to 3 nearby enemies, 6 times.
- **Open:** W does not raise his natural health regeneration, as it did in 4.20.

### Orianna (Ori) · `Orianna` [TEST]
Control mage who does everything through a ball: she sends it out, puts it on allies, and pulls everyone to it with R.
- **Test:** The ball drops where its ally died, and W goes off there. R does nothing to a target with a spell shield.

### Pantheon (Panth) · `Pantheon` [TODO]
Spear fighter who stuns with a leap, blocks attacks, and falls from the sky far away with R. This is the version before his 2019 rework.
- **Open:** The passive blocks any attack, even from small minions. The bonus hit on weak targets ignores on-hit damage and better critical hits. E and R lack effects on screen.
- **Decide:** Attack damage ratios are 1.3 (Q) and 0.5 (E), from the spell data. Our notes for 4.20 say 1.4 and 0.6.

### Poppy · `Poppy` [TODO]
Small duelist who smashes people into walls and picks one enemy with R; only that enemy can hurt her. This is the version before her 2015 rework.
- **Open:** Q and W also count attacks that missed. E can miss a moving target.
- **Test:** Her W armor and damage were 10 times too high and are now correct, so she is weaker than before.

### Quinn · `Quinn` [DISABLED]
Marksman who works with her eagle Valor. Nothing is built yet.
- **Hard parts:** R swaps her for the eagle, a melee form with its own abilities. Valor marks targets on his own.

### Rammus · `Rammus` [TEST]
Rolling armadillo tank who speeds into people, taunts them, and hurts those who attack him.
- **Test:** Q gives a short push, then the enemy can move. W cancelled early goes on cooldown. R damages turrets.

### Renekton (Croc) · `Renekton` [TODO]
Melee crocodile who collects Fury from attacks and spends it on a stronger Q, W or E.
- **Open:** Q heals from damage before armor, so it heals too much. W is one big hit instead of 2 or 3, so on-hit items work only once. E hits a path that is too wide, and at once.

### Rengar · `Rengar` [DISABLED]
Hunter who leaps from bushes and stalks targets unseen. Nothing is built yet.
- **Hard parts:** The leap from bushes and stealth, Ferocity that strengthens every fifth ability, and trophies for kills.

### Riven · `Riven` [TEST]
Melee fighter without mana who weaves attacks between many short dashes. Her third Q knocks up.
- **R:** Makes her stronger. Press again to send a wave that hurts wounded enemies more.
- **Open:** Q is ready again at once if she dies between two Q casts.
- **Test:** The third Q leaps and knocks up. R twice sends the wave.

### Rumble · `Rumble` [TEST]
Yordle in a machine that heats up with each ability. Warm is stronger, too hot locks his abilities. R is a burning line you draw.
- **Test:** Heat starts empty and falls when he stops casting. At full heat, abilities lock and attacks hit harder. Drag R to choose its direction.

### Ryze · `Ryze` [TODO]
Mage who casts constantly at one target: damage, root and a bouncing orb. Mana makes him stronger. This is the version before his reworks.

### Sejuani (Sej) · `Sejuani` [TEST]
Boar-riding tank who charges through people and stuns a group with a thrown ice weapon.
- **Open:** W cannot be pressed again to start the swing early. Not confirmed for 4.20.
- **Test:** R in the middle of Q: she keeps charging and stuns. W, then attack: the weapon swings four times.

### Shaco · `Shaco` [TEST]
Trickster assassin who turns invisible, stabs from behind, hides boxes that scare, and makes a copy of himself.
- **Open:** It is not confirmed whether R should end his Q invisibility.
- **Test:** Boxes attack enemies when he is on the red side. From the enemy side, nothing gives the clone away.

### Shen · `Shen` [TODO]
Energy tank who taunts with a dash and teleports to an ally anywhere on the map with a shield. This is the version before his sword rework.
- **Open:** Taunted enemies deal half attack damage to everyone, not only to Shen. Q hits at once instead of flying.
- **Decide:** The passive has a cooldown of 9 seconds from the data, while the tooltip says 8.

### Shyvana (Shyv) · `Shyvana` [TEST]
Half-dragon fighter who fills Fury and turns into a dragon with R, which makes her other abilities bigger.
- **Open:** She cannot use anything during the R flight.
- **Test:** R while spamming E: she lands at full distance and hits. Look at the dragon model.

### Singed · `Singed` [TEST]
Runs around leaving a poison trail, and throws enemies over his shoulder.
- **Open:** The W glue lands at once instead of flying.
- **Test:** Poison ticks steadily. Throwing someone into the glue roots them when they land.

### Sion · `Sion` [TEST]
Undead tank with a charged axe blow, a growing shield, and an unstoppable run with R. He keeps fighting for a while after death.
- **Test:** Hold Q fully and release. Charge R across a lane; Q does not stop it. Die, fight on as a zombie, then respawn normally.

### Sivir · `Sivir` [TEST]
Marksman with a returning blade, bouncing attacks, a speed boost for the team, and a shield that blocks one spell.
- **Test:** The next three W attacks bounce, never to allies. E blocks a spell and gives mana, but does not block attacks. Look at the returning Q.

### Skarner · `Skarner` [TEST]
Crystal scorpion who fights up close, then grabs one enemy with R and drags them away.
- **Test:** A few Q hits, then an attack: the sting stuns. R drags the enemy. R on a spell shield: he can still attack.

### Sona · `Sona` [TODO]
Music support with three auras: damage, healing and speed. R makes a line of enemies dance.
- **Passive:** Every third ability strengthens the next attack, depending on the last song.
- **Open:** The Q version of that attack adds 40% instead of 50%. Auras do not last longer when they touch allies.

### Soraka (Raka) · `Soraka` [TODO]
Healer who gives her own health to allies and heals the whole team with R, anywhere.
- **Open:** The Q star is only an effect with a timer, not a real projectile. It is not confirmed that R removes every healing reduction.

### Swain · `Swain` [TEST]
Mage who slows, roots and weakens enemies, then turns into a raven and drains everyone near. This is the version before his 2018 rework.
- **Open:** W does nothing if he dies before it lands.
- **Test:** The W ring appears, then roots. R switches the bird form on and off, and its cost climbs. Q slows and hits three times.

### Syndra · `Syndra` [TEST]
Mage who makes dark spheres, pushes and throws them, and hurls them all at one target with R.
- **Open:** The spheres that circle her are missing. The damage to a thrown unit is from memory, not from a source.
- **Test:** Q then E stuns with a sphere. W picks up a minion and throws it. R with several spheres out.

### Talon · `Talon` [TEST]
Melee assassin who jumps behind a target, silences it, and throws blades that come back. R makes him invisible.
- **Open:** The cooldown of R starts when the invisibility ends. A spell shield blocks only one pass of the returning blades.
- **Test:** W hurts both ways. E, then attack: more damage for 3 seconds. R blades return when he attacks or presses R again.

### Taric · `Taric` [TEST]
Gem knight support who heals, stuns one target, and strengthens nearby allies. Attacks after an ability shorten the Q cooldown. This is the version before his 2016 rework.
- **Test:** Q on himself shows the heal. Look at the W armor effect.

### Teemo · `Teemo` [TODO]
Small ranged scout who blinds, poisons with every attack, hides when he stands still, and plants invisible mushrooms.
- **Open:** Poison also affects inhibitors and the nexus. He gets the bonus for leaving stealth even when he dies.
- **Decide:** A mushroom thrown on another one bounces on. That came after 4.20 (patch 5.15). Keep it as `[CUSTOM]`?

### Thresh · `Thresh` [DISABLED]
Support with a hook he can follow, a lantern that carries an ally to him, and a box of walls. Nothing is built yet.
- **Hard parts:** The lantern needs an ally to click it, the hook has a second cast, and he collects souls from the dead.

### Tristana (Trist) · `Tristana` [TODO]
Marksman whose range grows with level. She jumps with W, which is ready again after a kill, and blasts people away with R.
- **Open:** E should halve all healing, but only lowers natural regeneration. Enemies explode after any kill, not only after attack kills.

### Trundle · `Trundle` [TODO]
Troll who bites, steals strength from a tank with R, and raises an ice pillar to block the way.
- **Open:** W shows nothing on the ground. The pillar effects use Xin Zhao's icon.

### Tryndamere (Trynd) · `Tryndamere` [TODO]
Melee attacker without mana who builds Fury for critical hits and cannot die for 5 seconds with R.
- **Open:** Missed attacks also give Fury.
- **Decide:** R keeps him at 1 health, from the spell data. Our notes for 4.20 say 30, 50 or 70 by rank.

### Twisted Fate (TF) · `TwistedFate` [FIX]
Card mage who picks one of three cards: blue for mana, red for area damage, gold for a stun. R shows all enemies and lets him teleport.
- **W [FIX]:** After he picks a card, the turning cards stay stuck on screen with the picked card on top.
- **Open:** Banshee's Veil stops the stun of a card, but not its damage.
- **Test:** After the R teleport he can move and cast at once. W and R are normal after dying during them.

### Twitch · `Twitch` [TEST]
Rat marksman who sneaks up unseen, stacks poison, and sets it all off with E. R shoots through a whole line.
- **Decide:** Bots have their own rule for when to use E. Keep it?
- **Test:** Stack poison, then E. R through a line of enemies. The W cask lands and slows, and leaves no odd object behind.

### Udyr · `Udyr` [TEST]
Melee fighter with four animal stances instead of normal abilities: tiger damage, turtle shield, bear stun, phoenix fire. He has no real ultimate.
- **Test:** Each stance changes his look and attacks. Bear stuns the same enemy once every five seconds. Phoenix breathes fire on the first and every third attack.

### Urgot · `Urgot` [TODO]
Ranged machine who locks missiles on targets hit by his E and swaps places with an enemy using R. This is the version before his 2017 rework.
- **Open:** E shows no flying grenade.

### Varus · `Varus` [DISABLED]
Archer with a charged long shot and marks that his abilities set off. Nothing is built yet.
- **Hard parts:** Q is charged while he walks, and the root of R spreads to nearby enemies.

### Vayne · `Vayne` [TODO]
Short-range marksman who tumbles, pins people to walls, and deals true damage with every third hit.
- **R:** Tumbling makes her invisible for a moment.
- **Open:** Casting E does not end that invisibility. With two Vaynes in a game, their marks and wall stuns can interfere.

### Veigar · `Veigar` [TODO]
Small mage whose Q kills give ability power for good. He traps enemies in a stunning cage and bursts one with R.
- **Open:** Very fast dashes can pass the cage without a stun.

### Vel'Koz (Vel) · `Velkoz` [TODO]
Long-range artillery mage. Q splits sideways, every third hit deals true damage, and R is a long ray.
- **Open:** After Q splits, the first projectile can go on and still hit something. The R ray does not turn on screen when he aims it elsewhere. E reports a missing projectile.

### Vi · `Vi` [DISABLED]
Brawler who charges a dash punch and hunts one target down with R. Nothing is built yet.
- **Hard parts:** Q is held to charge, W breaks armor every third hit, and R cannot be stopped.

### Viktor · `Viktor` [TODO]
Machine mage with a laser line, a gravity field that stuns, and a storm he steers. His own item upgrades his abilities.
- **Open:** If he dies during R, its cooldown goes wrong. The Q shield comes before the shot hits. W and R leave some effects behind.

### Vladimir (Vlad) · `Vladimir` [TEST]
Blood mage without mana who drains life with Q, sinks into a pool where nothing can target him, and makes a group take more damage with R.
- **Open:** E hits at once instead of with bolts. Life steal and spell vamp get no bonus from E. W ignores spell shields.
- **Test:** Four E stacks, then Q heals more. R bursts after 5 seconds. He is normal again after W.

### Volibear (Voli) · `Volibear` [TEST]
Bear who runs at people and throws them over his back, bites wounded enemies, and strikes with lightning in R. He heals a lot when low. This is the version before his 2020 rework.
- **Test:** The Q throw animation. W and R effects. His W attack speed was three times too high (180%) and is now 60%.

### Warwick (WW) · `Warwick` [TODO]
Wolf who heals with every attack, runs faster toward wounded enemies, and holds one down with R. This is the version before his 2017 rework.
- **Open:** Q heals from damage before magic resist, so it heals too much. E also senses invisible enemies. Each R strike may count his passive twice.

### Wukong (Monkey King) · `MonkeyKing` [TEST]
Fighter who leaves a copy of himself and turns invisible, dashes at several enemies, and spins with R to knock everyone up.
- **Open:** The copy explodes when it is killed early. Not confirmed for 4.20.
- **Test:** From the enemy side, the copy shows the same health as he had. E does nothing to a target with a spell shield.

### Xerath · `Xerath` [TEST]
Artillery mage with the longest reach: a charged beam, a blast, a stun, and three shots from very far away.
- **Test:** Hold Q and release: it goes where he aims at release. R fires three times or stops with a move order. E stuns the first enemy.

### Xin Zhao (Xin) · `XinZhao` [TODO]
Melee fighter who dashes in, knocks up with his third Q hit, and sweeps everyone away except the target he challenged. This is the version before his 2017 rework.
- **Open:** E dashes to where the target was, so it can miss someone who moves away. R pushes less far than in 4.20.

### Yasuo · `Yasuo` [DISABLED]
Sword fighter who dashes through minions, builds up a tornado, and joins knocked-up enemies in the air. Nothing is built yet.
- **Hard parts:** W must block projectiles, E can dash through each enemy only once in a while, and R needs a target in the air.

### Yorick · `Yorick` [TEST]
Gravedigger who sends three different ghouls and gives an ally a second life for 10 seconds. This is the version before his 2016 rework.
- **Open:** If Yorick dies before the marked ally does, the revive is lost. Not confirmed for 4.20.
- **Test:** W slows a lot first, then less near the ghoul. R on an ally who dies: see who gets the kill when the 10 seconds end.

### Zac · `Zac` [DISABLED]
Slime tank who pays health, collects pieces of himself, and slingshots in from far away. Nothing is built yet.
- **Hard parts:** When he dies he splits into pieces that can bring him back. E is a charged jump, and R bounces several times.

### Zed · `Zed` [TEST]
Ninja assassin whose shadows copy his abilities and swap places with him. R marks a target that later takes part of the damage again.
- **Open:** A spell shield raised after the R mark does not block its burst.
- **Test:** W, then Q and E: the shadow copies both. R, deal damage, wait 3 seconds: the mark bursts.

### Ziggs · `Ziggs` [DISABLED]
Bomb thrower who fights from far away and drops a giant bomb with R. Nothing is built yet.
- **Hard parts:** Q bounces over the ground, W throws him as well as enemies, and E is a field of mines.

### Zilean (Zil) · `Zilean` [TODO]
Time support who puts bombs on units, speeds up or slows, and brings an ally back from death with R.
- **Q:** A second bomb on the same unit sets off the first and stuns.
- **Open:** R can go off too early when a shield would have saved the ally. With two Zileans, one cannot set off the other's bomb.

### Zyra · `Zyra` [DISABLED]
Plant mage who grows her seeds into attacking plants with Q and E. Nothing is built yet.
- **Hard parts:** Seeds turn into two kinds of plants, and after death she can fire one last shot.
