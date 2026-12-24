# Laner AI (laning phase) — what was built, and what to look at when testing

Scope: the TOP, MID, ADC and SUP bots during the laning phase (0 to ~15 min). The jungler is unchanged.
Bots have no playstyle. Their aggression comes from the situation, and they use only what their team can see.

## Config
- `lane` is exactly one of TOP, MID, JUNGLE, ADC, SUP. Anything else logs a warning and the bot plays MID.
  `playstyle` and `role` are ignored, with a warning.
- Per-role fixed tuning: `GameServerLib/Configs/BotTuning.cs`. The jungler keeps its tested values.
- GameInfo.json: mirror 5v5. You play the blue jungler (Aatrox). Red has a Nunu bot jungler.

## Code (GameServerLib/Scripting/CSharp/Scripts/Core)
| File | What it does |
|---|---|
| GenericBot.Attack.cs | Every game tick, tracks each visible basic attack in progress or in flight (minions, turrets, champions). Exact wind-up, travel time and post-mitigation damage. Health prediction. Orbwalker that never cancels its own hit. |
| GenericBot.LaneView.cs | Lane picture: path, both waves, where they meet, wave balance, turrets, champions in lane. |
| GenericBot.Laning.cs | Shared state (stance, wave intent, danger, aggression) and the contracts between modules. |
| GenericBot.Trade.cs | Situational aggression and danger (enemy jungler last seen, missing laners, how far pushed). Stance: Passive / Neutral / Aggressive / AllIn / Flee. Kill check, short trades, kiting, fleeing (Flash only when lethal), joining an ally's gank, turret rules. |
| GenericBot.Lane.cs | Exact last hits (fired on the tick the minion becomes killable), prep hits under turret. Wave intent: freeze / hold / slow push / fast push / under turret / siege. Positioning behind the wave, recall timing, recall spot. |
| GenericBot.Support.cs | Stays with the ADC and never farms. Pokes the enemy laners when they walk up to last hit, peels, shields, follows up all-ins. |
| GenericBot.Ward.cs | Buys the trinket (all laners) and a Vision Ward (support). Wards river bushes, and the dragon area for the support. |
| GenericBot.LegacyFarm.cs | The old farming logic, kept only for the jungler. |

## Trace
In the server log (logger `Chronobreak.GameServer.BotTrace`), each laner prints a status line every 3 s:
- stance and the reason for it, aggression, danger;
- wave intent and the lane picture;
- target, hp/mana, gold, cs, items.

Notable events (recalls, trade casts) appear as `EVENT` lines.

## Known limits / things to watch
- Ability damage is a generic level-based estimate (there is no spell damage table). All-in decisions may be too
  bold or too timid until tuned.
- Crowd-control spells are recognised by keywords in the spell name. Missed ones are still cast, just not first when peeling.
- Positioning distances, the danger weights and recall gold thresholds are first guesses. Expect to tune them from your test.
- Lane minions in this engine never switch targets to defend their champion, so trading near minions is cheaper than in
  real League. The bots know this. Turrets do switch to a champion that hits an allied champion.
- Not tested in a live match yet (by agreement: you test).
