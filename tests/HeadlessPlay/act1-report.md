# Headless Act I checkpoints — 2026-11-23

One bot, then a party of two, play Act I over the real TCP protocol: no harness teleports and no
visibility or quest-state mutation. Each row is a quest step; `PASS` means the decoded quest state
reached the target step within the time limit.

Solo and party rows are from one gate run (`d3-night-gate.S8tO1H`) started directly at `72095/28`.
The direct-checkpoint rows name their own run.

## Solo

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72095/28 → 49 | 1 | PASS | 39.3 | Reached Old Tristram's exit gate; 0 new warnings/errors |
| 72095/49 → 39 | 1 | PASS | 7.2 | Walked to Adria's house; 0 new warnings/errors |
| 72095/39 → 41 | 1 | PASS | 0.0 | Approaching the house exposed the cellar objective; 0 new warnings/errors |
| 72095/41 → 51 | 1 | PASS | 0.1 | The party entered Adria's cellar; 1 new warnings/errors |
| 72095/51 → 43 | 1 | PASS | 2.4 | Inspected the cauldron; 1 new warnings/errors |
| 72095/43 → 45 | 1 | PASS | 3.0 | Defeated Captain Daltyn; 0 new warnings/errors |
| 72095/45 → 47 | 1 | PASS | 1.6 | Leah advanced the quest after Daltyn; 0 new warnings/errors |
| 72095/47 → 23 | 1 | PASS | 11.4 | Exited the cellar and reached the Cathedral exterior; 1 new warnings/errors |
| 72095/23 → 11 | 1 | PASS | 2.4 | Entered the first Cathedral level; 3 new warnings/errors |
| 72095/11 → 15 | 1 | PASS | 19.5 | Accepted Cain's encounter and entered his world; 0 new warnings/errors |
| 72095/15 intro | 1 | PASS | 31.1 | Decoded the encounter camera start and stop for every bot; 0 new warnings/errors |
| 72095/15 → 17 | 1 | PASS | 4.7 | Defeated the skeleton threatening Cain; 0 new warnings/errors |
| 72095/17 → 19 | 1 | PASS | 1.3 | Spoke with Cain after the fight; 0 new warnings/errors |
| 72095/19 → 32 | 1 | PASS | 7.9 | Followed Cain through the bookshelf exit to the Cathedral garden; 1 new warnings/errors |
| 72095/32 → 72221/41 | 1 | PASS | 58.5 | Reported to Leah and started A Shattered Crown; 0 new warnings/errors |
| 72221/41 → Act II | — | NOT RUN | — | Later checkpoints are not enabled for this route |


## Two bots

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72095/28 → 49 | 2 | PASS | 38.8 | Reached Old Tristram's exit gate; 0 new warnings/errors |
| 72095/49 → 39 | 2 | PASS | 53.2 | Walked to Adria's house; 0 new warnings/errors |
| 72095/39 → 41 | 2 | PASS | 0.0 | Approaching the house exposed the cellar objective; 0 new warnings/errors |
| 72095/41 → 51 | 2 | PASS | 0.2 | The party entered Adria's cellar; 2 new warnings/errors |
| 72095/51 → 43 | 2 | PASS | 2.4 | Inspected the cauldron; 0 new warnings/errors |
| 72095/43 → 45 | 2 | PASS | 16.6 | Defeated Captain Daltyn; 0 new warnings/errors |
| 72095/45 → 47 | 2 | PASS | 2.3 | Leah advanced the quest after Daltyn; 0 new warnings/errors |
| 72095/47 → 23 | 2 | PASS | 23.6 | Exited the cellar and reached the Cathedral exterior; 2 new warnings/errors |
| 72095/23 → 11 | 2 | PASS | 3.6 | Entered the first Cathedral level; 3 new warnings/errors |
| 72095/11 → 15 | 2 | PASS | 39.0 | Accepted Cain's encounter and entered his world; 0 new warnings/errors |
| 72095/15 intro | 2 | PASS | 31.0 | Decoded the encounter camera start and stop for every bot; 0 new warnings/errors |
| 72095/15 → 17 | 2 | PASS | 17.2 | Defeated the skeleton threatening Cain; 0 new warnings/errors |
| 72095/17 → 19 | 2 | PASS | 1.3 | Spoke with Cain after the fight; 0 new warnings/errors |
| 72095/19 → 32 | 2 | FAIL | 14.8 | _g_portal_rectangle_orange_bright (global ID 4100857310) was not revealed to Bot0Barbarian at X:76.2500, Y:163.7500 Z:-0.0000; 0 new warnings/errors |

The party stops at the bookshelf exit: the portal's scene stays revealed and the actor stays
visible, but its per-actor reveal entry is gone by the time the second bot is staged (#61, blocked).
## Direct checkpoints

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72095/32 → 72221/41 | 1 | PASS | 2.0 | Reported to Leah and started A Shattered Crown; 0 new warnings/errors |
| 72095/32 → 72221/41 | 2 | PASS | 2.0 | Reported to Leah and started A Shattered Crown; 0 new warnings/errors |
| 72221/41 → Act II | — | NOT RUN | — | Later checkpoints are not implemented |


## A Shattered Crown

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72221/41 → 43 | 1 | PASS | 8.1 | Haedrig asked the party to clear his cellar; 0 new warnings/errors |
| 72221/43 → 51 | 1 | FAIL | 13.7 | Bot0Barbarian used _g_portal_square_orange but did not enter trout_oldtristram_cellar_f; 1 new warnings/errors |
| 72221/41 → 43 | 2 | PASS | 8.1 | Haedrig asked the party to clear his cellar; 0 new warnings/errors |
| 72221/43 → 51 | 2 | FAIL | 13.7 | Bot0Barbarian used _g_portal_square_orange but did not enter trout_oldtristram_cellar_f; 1 new warnings/errors |
| 72221/35 → Act II | — | NOT RUN | — | Later checkpoints are not enabled for this route |

The cellar never loads from the town portal (#64): step 43 needs the player inside
`trout_oldtristram_cellar_f` next to `_trdun_blacksmith_cellardoor_breakable`.
## Still open

- `87700/66` gate-defense waves stall with two bots at level one (#65).
- `87700/27` Wretched Queen ends with both heroes dead after their single revival (#56).
- A party hero can die to ordinary Act I trash before Adria's house; the last party run ended at
  `72095/41 → 51` with `dead=True`.
- Act II is not reached. The last covered step is `72221/43`.
