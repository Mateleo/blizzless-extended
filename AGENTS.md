# Working on the server

Use a separate Git worktree and branch per concurrent change. In T3 select
worktree isolation for independent tasks. Share the base SHA, files owned,
and test scenarios with the integrating agent. Worktrees start at a commit,
so commit shared prerequisites before starting dependent tasks. Check
`git status --short` before staging and leave unrelated submodule edits alone.

## Verification

Run from the server repository root on Linux.

- `tools/check.sh fast` builds with warnings as errors and runs offline
  regressions, model checks, trace replay and property tests.
- `tools/check.sh ci` also exercises migration and login with Docker.
- `tools/check.sh play /absolute/path/to/game act1conv act1cain` targets
  Act I conversations and party progression. Omit scenario names for the
  standard play suite. Use the same read-only game installation across workers.
  Each invocation creates a disposable PostgreSQL container, config and logs.
  Workers under the same user coordinate port blocks through flock. Build
  outputs are local to the checkout, so use separate worktrees for builds.
- For a model change, run `tools/tla-check.sh` and review generated spec
  changes. State the bounds and fairness assumptions. Pair a model fix with
  a production regression when possible. Keep counterexamples reproducible.

The outer workspace's d3up and d3down scripts manage a shared real-client
pair. Coordinate ownership before launching or stopping that pair. For
independent real-client sessions isolate the display, Wine prefixes, writable
client data, accounts, server ports, database and logs. A successful bot
scenario alone cannot confirm rendered UI or real-client behavior.
