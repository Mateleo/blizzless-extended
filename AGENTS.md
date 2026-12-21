# Working on the server

Use a separate Git worktree and branch per concurrent change. In T3 select
worktree isolation for independent tasks. Share the base SHA, files owned,
and test scenarios with the integrating agent. Worktrees start at a commit,
so commit shared prerequisites before starting dependent tasks. Check
`git status --short` before staging and leave unrelated submodule edits alone.

## Codebase map

- `src/DiIiS-NA/` — Battle.net (`BGS-Server`), game server (`D3-GameServer`),
  REST/depot (`REST`), storage, config, and CASC loader (`Core`).
- `src/DiIiS-NA/D3-GameServer/GSSystem/StateMachines/` — pure state machines
  shared by production code and formal models.
- `src/DiIiSNet/` — generated protobuf types (`BZNET.csproj`). Do not hand-edit.
- `tests/TlaCs/` — C# TLA+ model checker, transpiler, and trace validator.
- `tests/FormalProofs/` — 7 TLA+ models, runtime trace replay, and `CsCheck`
  property-based tests.
- `specs/tla/` — generated `.tla`/`.cfg` specs cross-checked by TLC in CI.
- `tests/HeadlessPlay/` — in-process server + multi-bot TCP gameplay scenarios.

## Engineering rules

Follow [CONTRIBUTING.md](CONTRIBUTING.md): English only, minimal high-signal
comments (explain non-obvious protocol/wire/locking invariants, not what the
code already says), `.editorconfig` formatting, and **0 warnings** in Release.

- Keep `Game.UpdateLock` fast: do not run synchronous DB queries, world
  generation, or multi-round-trip `GameAccount` reads while holding it.
- Synchronize `GameAccount` DB mutations with `GameAccount.DbLock` (never lock
  on `DBGameAccount`, which fetches a fresh row on every access).
- Configuration and database isolation use `DIIIS_CONFIG_DIR` and `DIIIS_DB_*`
  environment variables (`IniDocument`, in-process `IBattleBackend` /
  `IGameServerBackend`). Never touch a live database from tests.
- Enable the shared Git hooks once per clone (`git config core.hooksPath .githooks`)
  to block AI `Co-Authored-By` lines and accidental direct pushes to `main`.

## Verification

Run from the server repository root on Linux:

- `tools/check.sh fast` — ShellCheck, Python lint and audit tests, Release
  build with `-warnaserror`, `TlaCs` self-tests, offline regressions
  (`LoggingRegression`, `CascStructOffsets`, `CombatRegression`,
  `CubeRegression`), and `FormalProofs`. Needs no Docker or game data.
- `tools/check.sh ci` — everything in `fast` plus a disposable Docker
  PostgreSQL 17 database migration, Cube reload check, and REST login.
- `tools/check.sh play /absolute/path/to/game [SCENARIO ...]` — everything in
  `ci` plus multi-client TCP bot scenarios against a read-only game install.
  Omit scenario names to run the default 14-scenario suite. Each invocation
  creates a disposable PostgreSQL container, config, and logs, and coordinates
  port blocks with `flock`, so multiple agents can run `play` concurrently.
- `tools/check.sh full /absolute/path/to/game` — everything in `ci` plus all
  HeadlessPlay scenarios split across `CHECK_JOBS` (default 2, max 4) parallel
  isolated containers. Use this as the pre-release gate instead of sequential
  runs.
- `CHECK_TRACES=1 tools/check.sh play /absolute/path/to/game smoke inventory` —
  records live `ServerTrace` transitions and replays them against the formal
  models. A scenario only validates the models it exercises.
- `CHECK_TIMINGS=1 tools/check.sh play /absolute/path/to/game act1handoff` —
  prints update-lock stalls and tick phases alongside scenario timings.
- `tools/tla-check.sh` — verifies `specs/tla/` matches `tests/FormalProofs/Models/`
  and, when `TLA2TOOLS_JAR=/absolute/path/to/tla2tools.jar` is set, cross-checks
  all 7 models with TLC (also enforced in CI with a checksum-pinned TLC release).
- `tools/review-pr.sh <PR#>` — fetches a pull request into a disposable
  worktree, test-merges it onto `dev`, runs `tools/check.sh` (with
  `CHECK_TRACES=1` and `CHECK_TIMINGS=1` in `play` mode) plus optional `--tlc`,
  and prints a Markdown verification report. Pass `--keep-worktree` to follow
  up manually.

For model changes, run `tools/tla-check.sh`, review generated `specs/tla/`
diffs, state bounds and fairness assumptions, and pair model fixes with a
production regression when possible.

## PR review

Use `tools/review-pr.sh <PR_NUMBER> [--tlc] [--mode fast|ci|play] [-- SCENARIOS...]`
to fetch a PR into a disposable worktree, test-merge it onto `dev`, run
`tools/check.sh` (with `CHECK_TRACES=1 CHECK_TIMINGS=1` in `play` mode), and
print a Markdown verification report without touching the current checkout. Pass
`--keep-worktree` for manual inspection or `--post-comment` to post the report.

## Retail-parity bugs

For tester reports that compare this server with retail (barks, menu rows, NPCs
present at the wrong story step, scripted fights), read
[docs/retail-parity.md](docs/retail-parity.md) first. The tester's retail clip
and the game data are the spec. Name the cause in the PR as *instance* or
*mechanism* (a row of its "Mechanism gaps" table), fix the mechanism when you
can, and add or update the beat row. Write the regression check from that row,
not from your own implementation. File anything else you notice as a new issue
instead of leaving it in a log.

## Real-client checks

Headless bot scenarios verify protocol, gameplay logic, and timing, but cannot
confirm rendered UI. When a rendered real-client check is needed on a Linux
host, coordinate ownership of the outer workspace's shared two-client setup
(`tools/d3up`, `tools/d3down`, `tools/d3redeploy` via `clientlock`).
