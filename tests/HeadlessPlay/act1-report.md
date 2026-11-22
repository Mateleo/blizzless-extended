# Headless Act I checkpoints — 2026-11-22

Tested over the local game TCP connection with `HEADLESS_FIRST_CHANCE=1`, a throwaway account database and no harness teleport shortcuts. These results cover The Fallen Star through step 60, not a full Act I playthrough.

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
| 87700/60 → Act II | — | NOT RUN | — | Later Act I checkpoints are not covered. |
