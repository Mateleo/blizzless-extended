# Headless Act I checkpoints — 2026-11-22

Tested over the local game TCP connection with `HEADLESS_FIRST_CHANCE=1`, a throwaway account database and no harness teleport shortcuts. The initial solo and two-bot runs completed The Fallen Star and defeated Captain Daltyn in Rescue Cain; the follow-up below reached Cathedral Level 1. Neither run finished Act I.

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 87700/-1 → 66 | 1 | PASS | 9.3 | Walked to Rumford; his conversation advanced the quest. No new warnings/errors. |
| 87700/66 → 42 | 1 | PASS | 22.2 | Cleared the gate-defense waves. Two new warnings/errors during teardown of another game. |
| 87700/42 → 75 | 1 | PASS | 9.0 | Entered the inn and Leah advanced the quest. One portal activation logged at Warn. |
| 87700/-1 → 66 | 2 | PASS | 9.2 | Rumford answered and advanced the quest. No new warnings/errors. |
| 87700/66 → 42 | 2 | PASS | 26.3 | Cleared the gate-defense waves. No new warnings/errors. |
| 87700/42 → 75 | 2 | PASS | 15.8 | Both bots entered the inn and Leah advanced the quest. Two portal activations logged at Warn. |
| 87700/66 → 42, direct start | 1 | PASS | 20.4 | The first player's walk into New Tristram triggered the waves; before the fix no monsters spawned. No new warnings/errors. |
| 87700/42 → 75, direct start | 1 | PASS | 4.0 | Entered the inn and advanced the inn conversation. |
| 87700/42 → 75, direct start | 2 | PASS | 5.9 | Both bots entered the inn and advanced the inn conversation. |
| 87700/75 → 46 | 1 | PASS | 4.1 | Cleared the inn and heard the barkeep. No new warnings or errors. |
| 87700/75 → 46 | 2 | PASS | 5.8 | Cleared the inn and heard the barkeep. No new warnings or errors. |
| 87700/75 → 46, direct start | 1 | PASS | 7.8 | Entered the inn and triggered the encounter by walking toward Leah. |
| 87700/75 → 46, direct start | 2 | PASS | 13.1 | Both bots entered and cleared the same encounter. |
| 87700/46 → 50 | 1 | PASS | 0.8 | Leah replied and advanced the quest. |
| 87700/46 → 50 | 2 | PASS | 0.7 | Leah replied and advanced the party's quest. |
| 87700/50 → 60 | 1 | PASS | 8.4 | Returned to town through the inn door and obtained Rumford's objective. |
| 87700/50 → 60 | 2 | PASS | 19.8 | Both bots returned through the inn door before Rumford advanced the quest. |
| 87700/46 → 50, direct start | 1 | PASS | 3.9 | Entered the inn before speaking to Leah. |
| 87700/46 → 50, direct start | 2 | PASS | 5.9 | Both bots entered the inn before speaking to Leah. |
| 87700/60 → 27 | 1 | PASS | 3.0 | Killed the first Wretched Mother. |
| 87700/60 → 27 | 2 | PASS | 20.4 | Killed the first Wretched Mother. |
| 87700/27 → 55 | 1 | PASS | 32.4 | Walked to and killed the Wretched Queen. |
| 87700/27 → 55 | 2 | PASS | 64.6 | Walked to and killed the Wretched Queen. |
| 87700/55 → 72095/7 | 1 | PASS | 2.4 | Activated Old Tristram, used the New Tristram waypoint, and spoke to Rumford. |
| 87700/55 → 72095/7 | 2 | PASS | 3.8 | Both bots returned by waypoint after inbox eviction; Rumford started Rescue Cain. |
| 72095/7 → 28 | 1 | PASS | 37.9 | Entered the Old Tristram ruins on foot. |
| 72095/28 → 49 | 1 | PASS | 0.0 | Reached Old Tristram's exit gate. |
| 72095/49 → 39 | 1 | PASS | 7.2 | Walked to Adria's house. |
| 72095/39 → 41 | 1 | PASS | 0.0 | Approaching the house exposed the cellar objective. |
| 72095/41 → 51 | 1 | PASS | 0.1 | Entered Adria's cellar; one portal activation at Warn. |
| 72095/51 → 43 | 1 | PASS | 2.4 | Inspected the cauldron. |
| 72095/43 → 45 | 1 | PASS | 2.2 | Defeated Captain Daltyn. |
| 72095/7 → 28 | 2 | PASS | 76.3 | Both bots entered the Old Tristram ruins on foot. |
| 72095/28 → 49 | 2 | PASS | 0.0 | Reached Old Tristram's exit gate. |
| 72095/49 → 39 | 2 | PASS | 14.3 | Walked to Adria's house. |
| 72095/39 → 41 | 2 | PASS | 0.0 | Approaching the house exposed the cellar objective. |
| 72095/41 → 51 | 2 | PASS | 0.1 | Both bots entered Adria's cellar; two portal activations at Warn. |
| 72095/51 → 43 | 2 | PASS | 2.4 | Inspected the cauldron. |
| 72095/43 → 45 | 2 | PASS | 7.4 | Defeated Captain Daltyn. |
| 72095/45 → 47 | 1 | PASS | 1.7 | Leah advanced the quest after Daltyn. |
| 72095/47 → 23 | 1 | PASS | 11.4 | Exited the cellar and reached the Cathedral exterior. |
| 72095/23 → 11 | 1 | PASS | 2.3 | Entered Cathedral Level 1 and decoded the arrival. |
| 72095/45 → 47 | 2 | PASS | 1.7 | Leah advanced the quest after Daltyn. |
| 72095/47 → 23 | 2 | PASS | 24.6 | Both bots exited the cellar and reached the Cathedral exterior. |
| 72095/23 → 11 | 2 | PASS | 3.6 | Both bots entered Cathedral Level 1 and decoded the arrival. |
| 72095/11 → Act II | — | NOT RUN | — | Later checkpoints are not covered. |

The Cathedral rows are from the mixed gate `d3-night-gate.tL5Dtx/gate-report.md`. Direct starts at
`72095/7` also reached Cathedral Level 1 in 2.4 s (solo) and 3.5 s (two bots) for the final portal step.
