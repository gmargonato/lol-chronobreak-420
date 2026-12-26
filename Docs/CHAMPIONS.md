# Champions

The one file for tracking our champions. Humans and AI agents both read and edit it.

## Basics

- **No ability has a cooldown above 60 seconds**, at any rank, passives included. This wins over every 4.20 value. Items and summoner spells are not affected.
- **The base is patch 4.20.** A skill that is not mentioned is meant to work as it did in 4.20.
- **`[CUSTOM]` is intended.** Never "correct" it back to 4.20.
- **Only the user gives `[DONE]`**, after playing the champion. Tests without the game client cannot show whether animations, projectiles and effects look right.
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

**What goes in an entry:** only what is custom, what is wrong, what must be checked in the game ("Check that..."), and questions for the user. One line per skill. Do not describe the champion or skills that work normally. Remove a line when it is settled. An entry without lines has nothing known to report.

**True for many champions**
- Most `[TODO]` champions have abilities that ignore spell shields (Sivir E, Nocturne W, Banshee's Veil).
- Skillshots with a wind-up, such as Ezreal Q, stop the caster for about 0.25 s.
- Casting during your own dash can stop the dash. Champions marked `[TEST]` or `[DONE]` have this handled where it mattered.

## Champions A to Z

### Aatrox · `Aatrox` [DONE] [CUSTOM]
- **Passive [CUSTOM]:** Ready every 60 seconds. While he revives he can walk, passes through units, and cannot be hurt or targeted.
- **R [CUSTOM]:** Minions and jungle camps flee from him, and he grows 25% (looks only, his hitbox stays the same).

### Ahri · `Ahri` [TEST]
- **Q:** Check that the orb returns to her body if she dies.
- **W:** The flames do not circle her before they fly.
- **E:** Check that charmed enemies walk to her and stop when it ends.
- **R:** Check that all three dashes work.

### Akali · `Akali` [TEST]
- **E:** Setting off the Q mark uses the current Q rank, not the rank it was thrown with.
- **R:** Check the dash animation and trail, and that pressing E or Q during the dash does not stop it.

### Alistar · `Alistar` [TEST]
- **W + Q:** Check that the combo hits every time, pressed quickly or slowly.

### Amumu · `Amumu` [TEST]
- **Passive:** Two Amumus stack it on one target. Not confirmed for 4.20.
- **Q:** Check the bandage and dash animation, and that pressing R in flight does not stop him.

### Anivia · `Anivia` [TEST]
- **Passive:** Check that the egg is ready again after 60 seconds.
- **W:** Check that the ice wall is visible and blocks the way.
- **R:** Check that pressing it again, or a silence, stops the storm.

### Annie · `Annie` [TEST]
- **Passive:** Check that the stun comes after four spells and the count then starts again.
- **R:** Tibbers dies when Annie dies. Should it stay like this? Also check his health bar and attack animation.

### Ashe · `Ashe` [TEST]
- **Q:** An attack with too little mana still slows once.
- **W:** Check the wind-up and the arrows.

### Azir · `Azir` [TODO]
- **Passive:** The Sun Disc appears at once, without a channel.
- **W:** Cast near an enemy turret, it always spends the soldier on the turret.
- **R:** Dashes may get through the wall.

### Blitzcrank (Blitz) · `Blitzcrank` [TODO]
- **E:** Can be wasted on a ward.

### Brand · `Brand` [TEST]
- **Passive:** Check that one spell burns four times, and that the burn effect shows.
- **Q:** If crowd control interrupts it, the mana and cooldown are still spent.

### Braum · `Braum` [DISABLED]
- **Passive:** Allies must be able to finish the four marks that stun.
- **W:** Needs a jump to an ally.
- **E:** Must block projectiles in front of him.

### Caitlyn (Cait) · `Caitlyn` [TEST]
- You played her on 2026-12-25 and were satisfied. Change to `[DONE]` if you agree.

### Cassiopeia (Cass) · `Cassiopeia` [TODO]

### Cho'Gath (Cho) · `Chogath` [TODO]
- **R:** The marker on killable enemies also shows when they should be hidden.

### Corki · `Corki` [TODO]
- **E:** Hits everything in the half circle in front of him instead of a narrow cone.
- **R:** Does not show the number of rockets or when the big one is next.

### Darius · `Darius` [DISABLED]
- **Passive:** Needs a bleed that stacks up to five times.
- **R:** Needs more damage per bleed stack, and a new cast after a kill.

### Diana · `Diana` [TEST]
- **Q:** Check the shape of the crescent. Pressed during the R dash, it stops the dash early, but the R damage still lands.
- **W:** The orbs are cast with Diana herself as the target, which was your change. Should it be marked `[CUSTOM]`? Also check that three orbs circle her.

### Dr. Mundo (Mundo) · `DrMundo` [TODO]
- **Q:** Flies a little short (975 instead of 1050).
- **W:** Turning it on gives one free hit.

### Draven · `Draven` [DONE] [CUSTOM]
- **Passive [CUSTOM]:** Uses the older Wicked Blades by default: critical hits and spinning axes make enemies bleed. The 4.20 passive is also built; `DRAVEN_PASSIVE` in `GameInfo.json` chooses.
- **R:** Turns around at once when it hits a champion, instead of slowing down first.

### Elise · `Elise` [DISABLED]
- **E (spider):** Must lift her out of reach.
- **R:** Needs two forms with separate cooldowns, and small spiders that follow her.

### Evelynn (Eve) · `Evelynn` [TODO]
- **Passive:** Only nearby champions reveal her. Turrets and Vision Wards do not.
- **R:** Hits at once and shows no effect.

### Ezreal (EZ) · `Ezreal` [FIX]
- **Q [FIX]:** The cast animation plays twice and two projectiles appear.
- **E:** Check that he lands on open ground when cast into a wall.

### Fiddlesticks (Fiddle) · `FiddleSticks` [TODO]
- **W:** Heals too much, because it ignores the target's magic resist.
- **E:** Cast again while the first still bounces, the two get mixed up.
- **R:** Hits 11 times instead of 10.

### Fiora · `Fiora` [TEST]
- **Q:** Can miss a target that moves far during the dash.
- **W:** Check that it does not block turrets.
- **E:** Gains speed when the attack starts, not when it hits.
- **R:** Bonus attack damage ratio is 0.75. Our old plan said 0.9, Riot's 4.20 data says 1.2. Which one? It can also end early if the main target cannot be targeted. Check the strikes and where she ends up.

### Fizz · `Fizz` [TEST]
- **E:** Check that he can hop a second time, and that nothing can target him until he lands.
- **R:** Check it on an enemy and on empty ground.

### Galio · `Galio` [TEST]
- **E:** Check that the wind path appears and speeds up allies.
- **R:** A spell shield blocks the taunt, but not the final blast. Check that enemies are freed when it ends or is interrupted.

### Gangplank (GP) · `Gangplank` [TEST]
- **Q:** Check that a last hit gives extra gold.
- **W:** Check that it works while he is stunned.

### Garen · `Garen` [TEST]
- **E:** Ignores spell shields, as in Riot's own script. Check that it spins six times and that he can attack right after.

### Gnar · `Gnar` [DISABLED]
- **Passive:** Needs two forms with different abilities, and a rage bar that changes him by itself.
- **Q:** Needs a boomerang he can catch.

### Gragas · `Gragas` [TODO]
- **Q:** Can go wrong if he dies or presses it again while the barrel is still flying.

### Graves · `Graves` [TEST]
- **Passive:** Check that armor rises slowly in a fight, up to 30.
- **W:** Check that the canister flies and leaves a cloud.
- **R:** Goes through minions and stops at the first champion, as in Riot's script. Our old plan expected otherwise. Should it stay?

### Hecarim (Heca) · `Hecarim` [DISABLED]
- **Passive:** Must turn movement speed into attack damage.
- **E:** Needs a knockback that grows with the distance he ran.
- **R:** Needs a charge that makes enemies flee.

### Heimerdinger (Heimer, Donger) · `Heimerdinger` [TEST]
- **Q:** With no turrets stored, it may still use up its short cooldown. Check that turrets attack what he attacks.
- **W, E:** Check that rockets and grenades are visible.
- **R:** Check the big version of Q, W and E.

### Irelia · `Irelia` [TODO]
- **Q:** Dashes to where the target was, not where it is.
- **R:** Heals too much, because it ignores the target's armor.

### Janna · `Janna` [TODO]
- **E:** The shield does not absorb true damage.

### Jarvan IV (J4) · `JarvanIV` [TEST]
- **E + Q:** If a spell shield blocks the Q damage, the knock-up still lands. Not confirmed for 4.20.
- **R:** He cannot use any ability during the leap. Check that the ring forms around the target.

### Jax · `Jax` [TEST]
- **Q:** Check that the jump looks right when E is pressed in the air.
- **E:** Also dodges turret shots. Check that pressing it again stuns and costs nothing.

### Jayce · `Jayce` [DISABLED]
- **E + Q (cannon):** The shot must get stronger when it passes through his gate.
- **R:** Needs two full sets of abilities.

### Jinx · `Jinx` [TEST]
- **Passive:** Check the speed boost after a kill.
- **Q:** Check that the minigun gains attack speed, also after dying with rockets on.

### Kalista · `Kalista` [DISABLED]
- **Passive:** Needs a hop after every attack.
- **E:** Must count the spears in each target.
- **R:** Needs a bond with one ally whom she can pull in and throw.

### Karma · `Karma` [TEST]
- **Q:** Check that the projectile shows, and that R then Q leaves a circle that explodes.
- **W:** Check that it roots an enemy who stays close and breaks when they leave.

### Karthus · `Karthus` [TODO]
- **W:** The wall disappears when he dies.

### Kassadin (Kass) · `Kassadin` [TODO]
- **W:** Damage from spells can set off its extra damage, which is meant for attacks only.

### Katarina (Kata) · `Katarina` [TODO]
- **Q:** Cast again while the first still bounces, the two get mixed up.

### Kayle · `Kayle` [TEST]
- **Passive:** Check that five attacks lower a champion's armor by 15%, no more.
- **R:** On an ally who is too far away, she walks there but never casts. The cause is in the engine. Check it on an ally in range.

### Kennen · `Kennen` [TEST]
- **Passive:** Check that a second stun soon after the first is shorter.
- **E:** Check that he can attack again after stopping it early.
- **R:** A spell shield blocks only one bolt.

### Kha'Zix (K6) · `Khazix` [DISABLED]
- **Passive:** Must detect isolated enemies.
- **R:** Needs invisibility, and an evolution for each ability that changes how it works and looks.

### Kog'Maw (Kog) · `KogMaw` [TEST]
- **Passive:** Check that he walks for 4 seconds, explodes, and respawns normally.
- **E:** A spell shield blocks the hit, but standing in the slime still slows.

### LeBlanc (LB) · `Leblanc` [TEST]
- **Passive:** Check from the enemy side that nothing gives the clone away.
- **W:** She cannot use anything during the dash (0.4 s at most).

### Lee Sin (Lee) · `LeeSin` [TODO]
- The user has their own changes to his effects on `sandbox`, not committed yet. Do not touch his files before those are in.
- **Q, W:** Both dashes go to where the target was, not where it is.
- **R:** Can move Malphite during Malphite's R.

### Leona · `Leona` [TEST]
- **E:** She still dashes when rooted, as in the original script. Check that pressing R in flight does not stop her.

### Lissandra (Liss) · `Lissandra` [DISABLED]
- **E:** Needs a claw she can move to by pressing E again.
- **R:** Must work differently on herself and on an enemy.

### Lucian · `Lucian` [DISABLED]
- **Passive:** Needs a double shot after each ability.
- **R:** Must fire in one direction while he walks.

### Lulu · `Lulu` [DISABLED]
- **Passive:** Needs her companion Pix, who moves to other units and shoots.
- **W, E:** Need different effects on allies and enemies.

### Lux · `Lux` [TEST]
- **W:** Check that it flies out and back and shields both ways.
- **E:** Check that it travels, and goes off when pressed again or by itself.
- **R:** A stun during the half-second cast does not stop the beam.

### Malphite (Malph) · `Malphite` [TEST]
- **Passive:** Check that the shield returns after 10 seconds without damage.
- **R:** Hits in a radius of 300, from Riot's script. The spell data says 270. Which one? Check that it still lands while someone tries to stun him.

### Malzahar (Malz) · `Malzahar` [TEST]
- **Passive:** Check that every fourth ability summons a creature.
- **E:** Check that it jumps from a dying minion to the next enemy.

### Maokai (Mao) · `Maokai` [TEST]
- **W:** Check that he reaches a target that walks away.
- **E:** A spell shield blocks the landing, but not the later explosion.
- **R:** Check that the button is normal after dying with R on.

### Master Yi (Yi) · `MasterYi` [TEST]
- **Passive:** Check that every fourth attack strikes twice.
- **Q:** If the target dies just as the dash starts, the cast is lost.

### Miss Fortune (MF) · `MissFortune` [TODO]
- **Q:** The second target is chosen loosely.
- **E:** A second cast replaces the first one.

### Mordekaiser (Morde) · `Mordekaiser` [TEST]
- **Q:** Uses total attack damage. Riot's 4.20 data says bonus. Which one?
- **R:** The ghost lacks the stronger stats it had in 4.20; the numbers could not be confirmed. The damaging aura on the ghost was removed. Should it stay removed? Check that R or Alt + right-click controls the ghost.

### Morgana (Morg) · `Morgana` [TEST]
- **W:** Check that it hurts wounded enemies more.
- **R:** The chains break at a distance of 625. Our old plan said 1050. Which one?

### Nami · `Nami` [TEST]
- **Passive, Q, W, R:** Check that the effects show.

### Nasus · `Nasus` [TEST]
- **Q:** A critical hit also multiplies the stack bonus. Not confirmed for 4.20. Bots use Q on their own for last hits. Should they keep that?
- **R:** Does not use up spell shields.

### Nautilus (Naut) · `Nautilus` [DISABLED]
- **Q:** The anchor must also catch walls.
- **R:** Needs a wave that chases one target and knocks up everyone on the way.

### Nidalee (Nida) · `Nidalee` [TODO]
- **Passive:** Speeds her up toward enemies she cannot see.
- **W (human):** The trap effect may stay on the ground.
- **Q (cougar):** Lacks its extra range.

### Nocturne (Noct) · `Nocturne` [TEST]
- **W:** Check that attacks go through, one spell is blocked, and he then gains attack speed.
- **E:** Check that the enemy runs away after 2 seconds.
- **R:** A spell shield does not block the darkness. Not confirmed for 4.20.

### Nunu · `Nunu` [TEST]
- **R:** Check that it does less damage when stopped early.

### Olaf · `Olaf` [DONE] [CUSTOM]
- **Q [CUSTOM]:** The axe stays on the ground. Press Q again for free: it shakes for 1 second, then flies back and deals 50% damage on the way. Touching it picks it up, even while it shakes.
- **W:** Does not raise his natural health regeneration, as it did in 4.20.
- **E [CUSTOM]:** Lightning strikes the target along with the true damage.
- **R [CUSTOM]:** Lightning hits up to 3 nearby enemies, 6 times.

### Orianna (Ori) · `Orianna` [TEST]
- **W:** Check that it goes off where the ball dropped after the ally carrying it died.

### Pantheon (Panth) · `Pantheon` [TODO]
- **Passive:** Blocks any attack, even from small minions.
- **Q:** Bonus attack damage ratio is 1.3, from the spell data. Our notes for 4.20 say 1.4. Which one?
- **E:** Ratio is 0.5, our notes say 0.6. Which one? Its bonus hit on weak targets ignores on-hit damage and better critical hits. The cone shows no effect.
- **R:** The landing shows no effect.

### Poppy · `Poppy` [TODO]
- **Q:** Also spent on attacks that missed.
- **W:** Its armor and damage were 10 times too high and are now correct, so she is weaker than before. Attacks that missed also count.
- **E:** Can miss a moving target.

### Quinn · `Quinn` [DISABLED]
- **Passive:** Her eagle Valor must mark targets on his own.
- **R:** Needs the eagle form with its own abilities.

### Rammus · `Rammus` [TEST]
- **Q:** Check that the push is short and the enemy can then move.
- **W:** Check that it goes on cooldown when cancelled early.

### Renekton (Croc) · `Renekton` [TODO]
- **Q:** Heals too much, because it ignores the target's armor.
- **W:** One big hit instead of 2 or 3, so on-hit items work only once.
- **E:** Hits a path that is too wide, and hits it at once instead of during the dash.

### Rengar · `Rengar` [DISABLED]
- **Passive:** Needs leaps from bushes, Ferocity that strengthens every fifth ability, and trophies for kills.
- **R:** Needs stealth, with a leap out of it.

### Riven · `Riven` [TEST]
- **Q:** Ready again at once if she dies between two casts. Check that the third cast leaps and knocks up.
- **R:** Check that the second press sends the wave.

### Rumble · `Rumble` [TEST]
- **Passive:** Check that heat starts empty and falls when he stops casting, and that abilities lock at full heat.
- **R:** Check that dragging chooses the direction.

### Ryze · `Ryze` [TODO]

### Sejuani (Sej) · `Sejuani` [TEST]
- **Q:** Check that pressing R during the charge does not stop her.
- **W:** Cannot be pressed again to start the swing early. Not confirmed for 4.20. Check that the weapon swings four times.

### Shaco · `Shaco` [TEST]
- **W:** Check that boxes attack enemies when he is on the red side.
- **R:** Not confirmed whether it should end his Q invisibility. Check from the enemy side that nothing gives the clone away.

### Shen · `Shen` [TODO]
- **Passive:** The cooldown is 9 seconds, from the data. The tooltip says 8. Which one?
- **Q:** Hits at once instead of flying.
- **E:** Taunted enemies deal half attack damage to everyone, not only to Shen.

### Shyvana (Shyv) · `Shyvana` [TEST]
- **R:** She cannot use anything during the flight. Check the landing distance and the dragon model.

### Singed · `Singed` [TEST]
- **W:** The glue lands at once instead of flying.
- **E:** Check that throwing someone into the glue roots them when they land.

### Sion · `Sion` [TEST]
- **Passive:** Check that he fights on after death, then respawns normally.
- **Q:** Check holding it fully and releasing.
- **R:** Check that pressing Q does not stop the charge.

### Sivir · `Sivir` [TEST]
- **Q:** Check that the blade leaves from her and returns.
- **W:** Check that three attacks bounce, and never to allies.

### Skarner · `Skarner` [TEST]
- **R:** Check that the enemy is dragged, and that he can still attack after a spell shield blocks it.

### Sona · `Sona` [TODO]
- **Passive:** The Q version adds 40% damage instead of 50%.
- **Q, W, E:** The auras do not last longer when they touch allies.

### Soraka (Raka) · `Soraka` [TODO]
- **Q:** The star is only an effect with a timer, not a real projectile.
- **R:** Not confirmed that it removes every healing reduction.

### Swain · `Swain` [TEST]
- **W:** Does nothing if he dies before it lands. Check that the ring appears before the root.
- **R:** Check the bird form when switching on and off.

### Syndra · `Syndra` [TEST]
- **Passive:** The spheres that circle her are missing.
- **W:** The damage to a thrown unit is from memory, not from a source.
- **R:** Check it with several spheres out.

### Talon · `Talon` [TEST]
- **W:** A spell shield does not block the returning blades if it was used up on the way out.
- **R:** The cooldown starts when the invisibility ends. A spell shield has the same gap as with W. Check that the blades return when he attacks or presses R again.

### Taric · `Taric` [TEST]
- **Q:** Check that the heal shows when cast on himself.
- **W:** Check the armor effect.

### Teemo · `Teemo` [TODO]
- **Passive:** He gets the bonus for leaving stealth even when he dies.
- **E:** Poison also affects inhibitors and the nexus.
- **R:** A mushroom thrown on another one bounces on. That came after 4.20 (patch 5.15). Should it stay as `[CUSTOM]`?

### Thresh · `Thresh` [DISABLED]
- **Passive:** Needs souls to collect from the dead.
- **Q:** Needs a second cast that pulls him to the target.
- **W:** Needs a lantern that an ally can click.

### Tristana (Trist) · `Tristana` [TODO]
- **E:** Should halve all healing, but only lowers natural regeneration. Enemies explode after any kill, not only after attack kills.

### Trundle · `Trundle` [TODO]
- **W:** Shows nothing on the ground.
- **E:** The pillar effects use Xin Zhao's icon.

### Tryndamere (Trynd) · `Tryndamere` [TODO]
- **Passive:** Missed attacks also give Fury.
- **R:** Keeps him at 1 health, from the spell data. Our notes for 4.20 say 30, 50 or 70 by rank. Which one?

### Twisted Fate (TF) · `TwistedFate` [FIX]
- **W [FIX]:** After he picks a card, the turning cards stay stuck on screen with the picked card on top. Also, Banshee's Veil stops the stun of a card, but not its damage.
- **R:** Check that he can move and cast right after the teleport.

### Twitch · `Twitch` [TEST]
- **W:** Check that the cask lands and leaves no odd object behind.
- **E:** Bots have their own rule for when to use it. Should they keep that?
- **R:** Check it through a line of enemies.

### Udyr · `Udyr` [TEST]
- **Q, W, E, R:** Check that each stance changes his look and attacks.
- **E:** Check that it stuns the same enemy only once every five seconds.
- **R:** Check that he breathes fire on the first and every third attack.

### Urgot · `Urgot` [TODO]
- **E:** Shows no flying grenade.

### Varus · `Varus` [DISABLED]
- **Q:** Must be charged while he walks.
- **W:** Needs marks that his other abilities set off.
- **R:** The root must spread to nearby enemies.

### Vayne · `Vayne` [TODO]
- **W, E:** With two Vaynes in a game, their marks and wall stuns can interfere.
- **R:** Casting E does not end the invisibility from Q.

### Veigar · `Veigar` [TODO]
- **E:** Very fast dashes can pass the cage without a stun.

### Vel'Koz (Vel) · `Velkoz` [TODO]
- **Q:** After it splits, the first projectile can go on and still hit something.
- **E:** Reports a missing projectile in the log.
- **R:** The ray does not turn on screen when he aims it elsewhere.

### Vi · `Vi` [DISABLED]
- **Q:** Must be held to charge.
- **W:** Must break armor every third hit.
- **R:** Needs a dash that cannot be stopped.

### Viktor · `Viktor` [TODO]
- **Q:** The shield comes before the shot hits.
- **W:** Leaves an effect behind.
- **R:** If he dies during it, the cooldown goes wrong. Leaves an effect behind.

### Vladimir (Vlad) · `Vladimir` [TEST]
- **W:** Ignores spell shields. Check that he is normal again afterwards.
- **E:** Hits at once instead of with bolts. Life steal and spell vamp get no healing bonus from it.
- **R:** Check that it bursts after 5 seconds.

### Volibear (Voli) · `Volibear` [TEST]
- **Q:** Check the throw animation.
- **W:** Its attack speed was three times too high (180%) and is now 60%. Check the effects.
- **R:** Check the effects.

### Warwick (WW) · `Warwick` [TODO]
- **Q:** Heals too much, because it ignores the target's magic resist.
- **E:** Also senses invisible enemies.
- **R:** Each strike may count his passive twice.

### Wukong (Monkey King) · `MonkeyKing` [TEST]
- **W:** The copy explodes when it is killed early. Not confirmed for 4.20. Check from the enemy side that it shows the same health as he had.

### Xerath · `Xerath` [TEST]
- **Q:** Check that it goes where he aims at release.
- **R:** Check the aiming of all three shots, and that a move order stops it.

### Xin Zhao (Xin) · `XinZhao` [TODO]
- **E:** Dashes to where the target was, so it can miss someone who moves away.
- **R:** Pushes less far than in 4.20.

### Yasuo · `Yasuo` [DISABLED]
- **W:** Must block projectiles.
- **E:** Must be limited to one dash through the same enemy every few seconds.
- **R:** Needs a target in the air.

### Yorick · `Yorick` [TEST]
- **W:** Check that it slows a lot first, then less near the ghoul.
- **R:** If Yorick dies before the marked ally does, the revive is lost. Not confirmed for 4.20. Check who gets the kill when the 10 seconds end.

### Zac · `Zac` [DISABLED]
- **Passive:** Must split him into pieces that can bring him back.
- **E:** Needs a charged jump.
- **R:** Needs several bounces.

### Zed · `Zed` [TEST]
- **W:** Check that the shadow copies Q and E.
- **R:** A spell shield raised after the mark does not block its burst. Check that it bursts after 3 seconds.

### Ziggs · `Ziggs` [DISABLED]
- **Q:** Must bounce over the ground.
- **W:** Must throw him as well as enemies.
- **E:** Needs a field of mines.

### Zilean (Zil) · `Zilean` [TODO]
- **Q:** With two Zileans, one cannot set off the other's bomb.
- **R:** Can go off too early when a shield would have saved the ally.

### Zyra · `Zyra` [DISABLED]
- **Passive:** Needs one last shot after death.
- **W:** Needs seeds that Q and E turn into two kinds of plants.
