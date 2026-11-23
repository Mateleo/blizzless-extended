# Headless Act I checkpoints — 2026-11-23

One bot, then a party of two, play Act I over the real TCP protocol: no harness teleports and no
visibility or quest-state mutation. Each row is a quest step; `PASS` means the decoded quest state
reached the target step within the time limit.

The first two tables preserve the pre-fix baseline (`d3-night-gate.S8tO1H`, direct `72095/28`).
The follow-up results below name their own runs.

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

Before the door fix, the party stopped at the bookshelf exit: the scene stayed revealed and the
actor stayed visible, but the leader lost its per-actor reveal entry while the second bot staged (#61).

## Rescue Cain after the door fix

`d3-night-gate.YSXKZO` finished the direct `72095/28` route with exit 0. Selected rows:

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72095/19 → 32 | 1 | PASS | 7.9 | Reached the Cathedral garden, level area 19938 |
| 72095/19 → 32 | 2 | PASS | 9.8 | Both bots used the bookshelf portal and reached level area 19938 |
| 72095/32 → 72221/41 | 1 | PASS | 58.4 | Reported to Leah and started A Shattered Crown |
| 72095/32 → 72221/41 | 2 | PASS | 58.4 | Both bots decoded the start of A Shattered Crown |

In the same batch, the mixed scenario suite ran both campaigns from the start of The Fallen Star.
The bookshelf passed at 7.8 s solo and 10.0 s with two bots. Both reached `72221/41` (58.0 s and
58.5 s for the last checkpoint). The mixed suite passed 11/11, CombatRegression 81/81, and
monster-health 3/3. This mixed route does not run the later Crown checkpoints.

A third bookshelf run from `72095/28` (`d3-cemetery.05gkqU/72095-report.md`) passed at 7.9 s solo
and 9.7 s with two bots. The process timed out afterward, so this is a bookshelf repeat only.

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

The preceding rows were recorded before opening the actual blocking door and fixing its portal
reveal (#64). In `d3-crown-reveal.R092f1`, both bot counts entered `trout_oldtristram_cellar_f`.

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72221/43 → 51 | 1 | PASS | 29.0 | Entered Haedrig's cellar and cleared the zombies |
| 72221/51 → 45 | 1 | PASS | 6.7 | Heard Mira's conversation and defeated her |
| 72221/45 → 35 | 1 | PASS | 0.2 | Haedrig gave the north-gate objective |
| 72221/43 → 51 | 2 | FAIL | 127.3 | Entered cellar; 13 of 14 zombies killed before the deadline, both bots alive |

`d3-crown-verify.GbwrXN` separated entry from combat and gave the cellar fight up to 150 seconds.
Direct `72221/43` and `72221/35` both exited 0.

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 72221/43 cellar entry | 1 | PASS | 13.7 | Decoded entry to Haedrig's cellar |
| 72221/43 cellar entry | 2 | PASS | 25.2 | Both bots decoded entry to Haedrig's cellar |
| 72221/43 → 51 | 1 | PASS | 17.6 | Cleared all 14 zombies |
| 72221/43 → 51 | 2 | PASS | 119.5 | Cleared all 14 zombies |
| 72221/51 → 45 | 1 | PASS | 6.8 | Defeated Mira |
| 72221/51 → 45 | 2 | PASS | 35.2 | Defeated Mira |
| 72221/45 → 35 | 1 | PASS | 0.3 | Spoke to Haedrig |
| 72221/45 → 35 | 2 | PASS | 0.2 | Spoke to Haedrig |
| 72221/35 → 25 | 1 | PASS | 7.4 | Opened the north gate from the cellar route |
| 72221/35 → 25 | 2 | PASS | 12.1 | Both bots decoded the north-gate objective completion |
| 72221/35 → 25 (direct) | 1 | PASS | 10.8 | Opened the north gate from the checkpoint |
| 72221/35 → 25 (direct) | 2 | PASS | 10.8 | Both bots decoded the objective completion |

## Still open

- `87700/66` gate-defense waves intermittently stall in mixed two-bot runs (#65); a direct party start cleared them in 43.2 s.
- `87700/27` Wretched Queen ends with both heroes dead after their single revival (#56).
- Before the ladder route, `72221/25 → 37` failed for both bot counts directly (`d3-cemetery.05gkqU`) and after opening the north gate (`d3-cemetery-gate.qFaxzU`). The closest walkable point was 538.6 units from the cemetery gate marker (#66).
- After opening the north gate, the ladder route (`d3-cemetery-verify.XARPdd`) passed `72221/25 → 37` solo in 23.4 s and with two bots in 57.3 s. Every bot decoded the ladder's arrival in the Weeping Hollow before walking to the cemetery. The crypt and Act II were not exercised.
- A party hero can die to ordinary Act I trash before Adria's house; one party run ended at
  `72095/41 → 51` with `dead=True`.
- Act II is not reached. The mixed route reached `72221/41`; the continuous Crown route reached `72061/30` with both bot counts.

### Direct Defiled Crypt checkpoint (#67)

`d3-crypt.PPOA8x` failed solo on an unrevealed portal selected by world alone. The party
failed earlier on a rejected movement packet. Selecting the quest-assigned entrance
and verifying its decoded destination fixed entry for both bot counts. In the first
passing entry run (`d3-story-crypt.7U2Qqg`), the wrapper timed out before the party's
crown-holder check. `d3-crypt-holder.esTXxQ` completed both checks with exit 0:

| Checkpoint | Solo | Two bots |
| --- | --- | --- |
| `72221/37` Defiled Crypt entry | PASS, 42.0 s | PASS, 76.3 s |
| `72221/37 → 59` Leoric's crown holder | PASS, 39.9 s | PASS, 69.8 s |

### Chancellor and crown pickup (#68)

`d3-chancellor.yCtm6f` repeated crypt entry and the holder successfully for both counts.
Solo defeated the Chancellor (`59 → 61`, 1.9 s) and recovered the crown (`61 → 54`,
0.4 s). The party failed the 100-second fight after 174 attacks: both heroes were dead
after one corpse revival each during the encounter. Crown pickup was not run in party.
The solo server log warns that the Chancellor's death animation was not found; rendering
is unverified. A fresh level-one repeat (`d3-crown-artisan.LtIxIE`, direct `72221/37`)
passed the Chancellor fight, pickup, and town return for both counts, then failed the
Haedrig reveal. This does not establish why the earlier reused-hero party wiped.

### Crown return and turn-in (#69)

The continuous cellar-to-turn-in run (`d3-crown-natural.1ac59g`, fresh heroes, direct
`72221/43`) exited 0. It used Haedrig's cellar conversation to unlock the artisan,
walked through the north gate and cemetery, and used the story crypt entrance without
returning to the ladder. Selected rows:

| Checkpoint | Solo | Two bots |
| --- | --- | --- |
| `72221/37` Defiled Crypt entry from the cemetery | PASS, 6.8 s | PASS, 11.3 s |
| `72221/59 → 61` Chancellor Eamon | PASS, 3.3 s | PASS, 9.7 s |
| `72221/61 → 54` Crown pickup | PASS, 0.4 s | PASS, 0.4 s |
| `72221/54` Town portal return | PASS, 0.3 s | PASS, 0.6 s |
| `72221/54 → 72061/30` Haedrig turn-in | PASS, 2.1 s | PASS, 2.1 s |

Direct step 54 failed with either bot count because quest replay did not unlock the
artisan for the heroes joining later. The natural run confirmed the artisan conversation
and decoded the new quest for every bot. No server change was made for this checkpoint.

### Reign of the Black King

`d3-king-garden.9FvHYO` directly started `72061/30` and exited 0. The bots opened the
town waypoint window, selected the Cathedral Garden (area 19938 in the same world),
and each decoded step `28`: PASS in 0.7 s solo and 1.4 s with two bots. This direct
run did not verify the transition from the Crown turn-in to the Garden.
