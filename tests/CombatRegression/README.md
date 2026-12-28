# Combat regression checks

```sh
dotnet run --project tests/CombatRegression
```

Offline checks on the production code: packet framing and ordering, targeting, movement, skills, legendary powers and gems,
the combat meter, conversation eligibility and the playthrough detector rules. No server, database or game data. A nonzero
exit is a failure; the malformed-packet cases log parse errors before they pass.

| Option | Adds |
| --- | --- |
| `--assets` | Checks against the installed game data |
| `--gem-tooltips` | Legendary gem tooltips, with `D3_LOD_GAMEBALANCE` set to an extracted `Items_Legendary.gam` |
| `--monster-health <game dir>`, `--guardians-path <game dir>` | Only that check, on the installed game data |

The fixtures are inert actors: they prove the server's arithmetic and state, not spawning, visuals or parity with live.
What is still unverified per power is in [legendary powers](../../docs/legendary-powers.md).
