# Working on the server

One Git worktree and branch per concurrent change (T3 worktree isolation for independent tasks). Worktrees
start at a commit, so commit shared prerequisites before starting dependent tasks. Check `git status --short`
before staging and leave unrelated submodule edits alone.

## Codebase map

- `src/DiIiS-NA/` — Battle.net (`BGS-Server`), game server (`D3-GameServer`), REST/depot (`REST`), storage,
  config, and CASC loader (`Core`).
- `src/DiIiS-NA/D3-GameServer/GSSystem/StateMachines/` — pure state machines shared by production code and the
  formal models.
- `src/DiIiSNet/` — generated protobuf types (`BZNET.csproj`). Do not hand-edit.
- `tests/TlaCs/` — C# TLA+ model checker, transpiler, and trace validator.
- `tests/FormalProofs/` — TLA+ models, runtime trace replay, and `CsCheck` property tests; `specs/tla/` holds the
  generated specs TLC cross-checks in CI.
- `tests/HeadlessPlay/` — in-process server + multi-bot TCP gameplay scenarios; `tools/campaign-audit/` checks
  their (and real clients') campaign traces.

## Engineering rules

Follow [CONTRIBUTING.md](CONTRIBUTING.md): English only, minimal high-signal comments (non-obvious
protocol/wire/locking invariants, not what the code says), `.editorconfig` formatting, **0 warnings** in Release.

- Keep `Game.UpdateLock` fast: no synchronous DB queries, world generation, or multi-round-trip `GameAccount`
  reads while holding it.
- Change an account's row only through `GameAccount.Change`: outside a game every read of `DBGameAccount` is a fresh copy.
- Game code saves through `DbWriteQueue` (`GameDbSession`, `Toon` and `GameAccount` setters): in order, off the game
  thread. Work you queue must not take a lock, and a row's `Id` stays 0 until it is saved. Code with its own session
  flushes the queue first.
- Tests isolate config and databases with `DIIIS_CONFIG_DIR` and `DIIIS_DB_*` (`IniDocument`, in-process
  `IBattleBackend` / `IGameServerBackend`). Never touch a live database from tests.
- Enable the shared hooks once per clone (`git config core.hooksPath .githooks`): they block AI
  `Co-Authored-By` lines and direct pushes to `main`.

## Traps

Each of these compiled, passed CI and was still wrong. `tools/source-guards.sh` and `CubeRegression` catch some.

- `Actor.GlobalID` and `TickCounter` restart in every `Game`, so static state keyed by them mixes games.
- `Resource_Cur` keys are `HeroTable.Resource` values: 1 is Arcanum, 6 is Discipline.
- The server adds new mapped columns at startup (`SchemaUpdate`); operators never run SQL. Rows that already exist
  read an undeclared default as 0, so declare `.Not.Nullable().Default("...")` with the entity's initial value.
- `InventoryGrid.AddItem` drops the item on the floor when the bag is full. Check `HasFreeSpace` first.
- `Hireling` is an `InteractiveNPC`, and `Actor.Quality` feeds damage, loot and rift progress. Check subclasses and
  readers before changing a shared type or property.
- Skill costs and formulas come from the installed 2.8.0.99920 data, not from memory of other patches.

## Verification

Run from the repository root on Linux:

- `tools/check.sh fast` — ShellCheck, Python lint and audit tests, Release build with `-warnaserror`, `TlaCs`
  self-tests, offline regressions (`LoggingRegression`, `CascStructOffsets`, `CombatRegression`,
  `CubeRegression`), and `FormalProofs`. No Docker or game data.
- `tools/check.sh ci` — `fast` + disposable PostgreSQL 17 migration, Cube reload check, REST login.
- `tools/check.sh play /abs/path/to/game [SCENARIO ...]` — `ci` + TCP bot scenarios (default suite) in a
  disposable database; safe to run concurrently.
- `tools/check.sh full /abs/path/to/game` — `ci` + every HeadlessPlay scenario across `CHECK_JOBS` (default 2,
  max 4) isolated containers. The pre-release gate.
- `CHECK_TRACES=1` replays live `ServerTrace` transitions against the formal models (only the models a scenario
  exercises); `CHECK_TIMINGS=1` prints update-lock stalls and tick phases.
- `tools/tla-check.sh` — `specs/tla/` matches `tests/FormalProofs/Models/`; with `TLA2TOOLS_JAR` set it also runs
  TLC. For model changes, review the generated diffs, state bounds and fairness, and pair model fixes with a
  production regression when possible.
- `tests/HeadlessPlay/solo-act.sh ACT NEW_DIR --game DIR` — a bot plays a whole act (6 to 30 minutes). Run the acts a
  shared change can reach (quests, conversations, visibility, portals, spawning).
- `tools/review-pr.sh <PR#> [--tlc] [--mode fast|ci|play] [-- SCENARIOS...]` — test-merges a PR onto `dev` in a
  disposable worktree, runs the checks, prints a Markdown report (`--keep-worktree`, `--post-comment`).

## Retail-parity bugs

For tester reports comparing this server with retail (barks, menu rows, NPCs at the wrong story step, scripted
fights), read [docs/retail-parity.md](docs/retail-parity.md) first. The retail clip and the game data are the
spec. Name the cause in the PR as *instance* or *mechanism* and fix the mechanism when you can. Write the regression
check from what retail does, not from the implementation, and update that page's rules, choices and open points. File
anything else you notice as a new issue.

## Real-client checks

Bot scenarios verify protocol, gameplay logic and timing, not rendered UI. For a rendered check on Mimas, the
d3offline workspace's `tools/d3stack up` gives your session its own server build, databases and real clients
(see that workspace's README).
