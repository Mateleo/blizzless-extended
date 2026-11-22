# Headless Act I checkpoints — 2026-11-22

Tested over the local game TCP connection with `HEADLESS_FIRST_CHANCE=1`, a throwaway account database and no teleports. These results cover The Fallen Star through step 42, not a full Act I playthrough.

| Quest / step | Bots | Result | Time (s) | Detail |
| --- | ---: | --- | ---: | --- |
| 87700/-1 → 66 | 1 | PASS | 9.3 | Walked to Rumford; his conversation advanced the quest. No new warnings/errors. |
| 87700/66 → 42 | 1 | PASS | 20.8 | Cleared the gate-defense waves. Two new warnings/errors from another game closing and overrunning a tick. |
| 87700/-1 → 66 | 2 | PASS | 9.2 | Rumford answered and advanced the quest. No new warnings/errors. |
| 87700/66 → 42 | 2 | PASS | 22.6 | Cleared the gate-defense waves. No new warnings/errors. |
| 87700/66 → 42, direct start | 1 | PASS | 20.4 | The first player's walk into New Tristram triggered the waves; before the fix no monsters spawned. No new warnings/errors. |
| 87700/42 → Act II | — | NOT RUN | — | Later Act I checkpoints are not covered. |
