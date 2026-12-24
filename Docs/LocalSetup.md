Local setup
==========
After closing the previous match and its server, double-click run.bat.
Keep the server console open while playing; close it after playing.

## Example match

Player: the human, blue team, Aatrox (skin 0), jungle, the reworked Summoner's Rift (map 11, the only map we play).
Starting level: 6 on Summoner's Rift. Spend the skill points before casting.
Smite: summoner spell 1 (D). Flash: summoner spell 2 (F).
Mana costs enabled. Cooldowns enabled.
First lane minions, spawn announcement and passive gold: 20 seconds. Waves meet at about 0:44 (mid) and 0:54 (top/bot).
Jungle camps (buffs and small camps): 45 seconds. Dragon: 2:30. Baron: 10:00.
Wave interval: 30 seconds. Individual minion interval: 800 milliseconds.
Mirror match, 5v5. BLUE: the human player (Aatrox jungle) with bots Garen top, Annie mid, Sivir ADC, Lux support.
RED: bots Garen top, Nunu jungle, Annie mid, Sivir ADC, Lux support.

Bots: add an entry to "players" with only champion, team and lane:
  { "bot": true, "champion": "Annie", "team": "RED", "lane": "MID" }
  lane: exactly one of TOP, MID, JUNGLE, ADC or SUP (ADC and SUP play bot lane together: the ADC takes the
  last hits, the support never farms and plays around its ADC). Any other value is logged and plays MID.
  Bots have no playstyle and no "role" key (both are ignored with a warning): the lane sets the role, and how
  aggressive a laner plays is decided from the situation (health, levels, items, cooldowns, wave, turrets,
  where the enemy jungler was last seen), using only what its team can see.
  Optional: "ai" (champion-specific tree, e.g. "Garen"; default is the generic bot that works for any champion),
  or any normal player field (name, skin, summoner1, runes...) to override the generated value.
  Name, icon, rank, skin, summoner spells, runes and masteries are generated from the champion and role.
  Summoner spells: every bot always has Flash. Jungle: Smite. Top: Ignite or Teleport. Mid: Ignite.
  ADC: Heal or Barrier. Support: Heal, Ignite or Exhaust. A summoner2 in the bot entry overrides the random pick.
  The server log prints each generated bot and the BOT_SEED used; set gameInfo.BOT_SEED to repeat a lineup.
  Jungle bots: optional "jungleStart": "BLUE" or "RED" (default random). The nearest lane leashes the first buff
  (top for the buff by top lane, the bot pair for the buff by bot lane; mid never leashes). The jungler then clears its whole side once in order
  (from blue: Blue, Great Wraith, Wolves, Wraiths, Red, Golems; from red: the reverse), with no ganks or invades.
  After that it picks, about once a second, the best of: farm a camp, wait for one, go home, gank a lane, or
  invade an enemy camp. It invades only when it is safe, and nearby laners come when it calls for help.
  Laners (laning phase): exact last hits (they track every attack in flight on each minion, including turret
  shots), freeze / hold / slow push / fast push / siege the wave as the situation calls for, stand behind their
  own minions and out of enemy turret range, trade when the enemy walks up to last hit or wastes a spell, go all-in
  when the kill math says so, kite with attack-move timing, back off when the enemy jungler may be near, join an
  ally's gank, ward river bushes with the trinket (supports also Sightstone and a Vision Ward), and recall at good
  moments (after shoving the wave, with enough gold for an item) from a spot behind their turret.

Pacing: the "pacing" section of GameInfo.json sets the first spawn times (Summoner's Rift) and the experience rate for
  everyone. Camps spawn at 0:45 on purpose, just before the side lane waves meet at about 0:54 (the
  server log prints a warning about it). These values override the timers in the map's Lua scripts; a missing one uses the script's.
  xp.bonusPercent is extra experience from every source. xp.sharedMinionPercent is the total minion experience when
  two or more champions share it. Bots also get aiBuffs.experiencePercent on top.

AI buffs: the "aiBuffs" section of GameInfo.json gives bots (never humans) a handicap bonus. "enabled": false turns
  it off. Numbers are percentages (10 = +10%) unless named Flat/Per10Seconds; negatives lower the stat.
  Knobs: damageDealtPercent, damageTakenPercent, healthRegenPercent, manaRegenPercent, cooldownReductionPercent,
  goldPer10Seconds, experiencePercent, respawnTimePercent, healthPercent, attackDamagePercent, abilityPowerPercent,
  armorFlat, magicResistFlat, attackSpeedPercent, moveSpeedFlat. The server log prints the active values at start.
  Exception: jungleDamageDealtPercent and jungleDamageTakenPercent apply to anyone carrying Smite, humans included,
  only against jungle monsters (Dragon and Baron too). They make up for clearing without a leash. Smite's own damage
  is unchanged. "enabled": false turns these off too. Humans get no buff icon for them.
  Buffed bots show a "Bot Advantage" buff icon (Blitzcrank Overdrive) whose tooltip lists the active bonuses.
  To display it, the server installs DATA/Spells/BotAdvantage.luaobj and one tooltip line in
  the client's text file into the client when it auto-starts the client (original backed up as
  *.txt.botbuff.original). The text file is DATA/menu/fontconfig_<language>.txt, with the language taken from
  DATA/cfg/defaults/locale.cfg (en_GB in this install).

Bots in the loading screen: the server gives each bot its own player id and a unique name
  there (the second "Lux Bot" ends in an invisible space), so two bots with the same champion show
  their own skin and spells. In the match the client reads bot names from its own files, not from the server. When it
  auto-starts the client, the server writes DATA/Characters/X/Scripts/XBotSummonerSpellsCLASSIC.inibin for each bot
  (original backed up as *.inibin.original) and adds a missing "X Bot" name to the same text file.

Player order: the server sorts each team as TOP, JUNGLE, MID, ADC, SUP, whatever the order in GameInfo.json,
  for the loading screen, the scoreboard and the ally portraits.

## Server files
The server runs from **Runtime/Server/GameServerConsole.dll** with **Settings/GameInfo.json** and **Settings/GameServerSettings.json**.
It requires 64-bit .NET 8.
Rebuild from the Game folder with the following command.
    powershell -ExecutionPolicy Bypass -File tools\deploy.ps1

For background sessions, redirect output to Runtime/Logs/server.stdout.log and Runtime/Logs/server.stderr.log. Batch launches show output in the server console.

## Draven

Passive selection in GameInfo.json under gameInfo
  Set DRAVEN_PASSIVE to "WickedBlades" for the four-second physical bleed on
  spinning axe hits and critical attacks, or "LeagueOfDraven" for Adoration.
  Changes take effect next match. Omitting the key selects LeagueOfDraven.
  run.bat syncs the English HUD and both passive icons before client launch.
  WickedBlades uses the installed Hemorrhage icon. Keep the two .dds.original
  files for restoration. Launch with LeagueOfDraven to restore the original HUD
  before disabling syncDravenHud in GameServerSettings.json.

Draven diagnostics: prepared scripts load from the running server directory.
Spell activations appear as "Draven cast" in server.stdout.log.
Verified in the launched match: Q, W, E, R and R recall activation.
Combat damage, axe catches and all skin effects still require gameplay verification.

Latest Q/E update: persistent per-hand Q effects and left/right attack variants;
return timing follows client spell data, with fixed-duration missile replication.
E projectile launches after one cast. Rebuilt successfully; visual retest pending.
