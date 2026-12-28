# Contributing to Blizzless Extended

Thanks for helping improve Blizzless Extended. This guide covers local setup, code standards, testing, and how to submit changes.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- PostgreSQL 17 (or Docker with `docker compose up -d db`)
- Git with submodule support (`external/CascLib`)
- On Linux: `cmake`, `make`, and a C/C++ compiler (`build-essential` / `base-devel`) to build `libCascLib.so`
- A local install of **Diablo III 2.8.0.99920** for running the game-data tests and live server

## Getting started

```sh
git clone --recursive https://github.com/Mateleo/blizzless-extended.git
cd blizzless-extended
```

If you already cloned without `--recursive`, initialize submodules with:

```sh
git submodule update --init --recursive
```

Build the solution:

```sh
dotnet build src/Blizzless-D3.sln -c Release
```

Publish a runnable server (also builds `libCascLib.so` on Linux on first run):

```sh
dotnet publish src/DiIiS-NA/Blizzless.csproj -c Release -o publish
```

## Repository layout

| Path | Contents |
| --- | --- |
| `src/DiIiS-NA/` | Battle.net (`BGS-Server`), game server (`D3-GameServer`), REST/depot (`REST`), storage and CASC loader (`Core`) |
| `src/DiIiSNet/` | Generated protobuf message types (`BZNET.csproj`). Do not hand-edit generated boilerplate |
| `src/Shared/` | Shared types between the server and tools (e.g. CombatMeter protocol) |
| `tests/` | Regression suites (`LoggingRegression`, `CascStructOffsets`, `CombatRegression`, `CubeRegression`), formal proofs (`TlaCs`, `FormalProofs`), and `HeadlessPlay` |
| `specs/tla/` | Generated TLA+ specifications and configs cross-checked with TLC in CI |
| `tools/` | Native CascLib build scripts, client launcher scripts, protocol inspection scripts, and the `campaign-audit` trace checker |
| `docs/` | [2.8.0 compatibility](docs/2.8.0-compatibility.md), [client messages](docs/client-message-coverage.md), [battle.net coverage](docs/bgs-coverage.md), [retail parity](docs/retail-parity.md), [legendary powers and Kanai's Cube](docs/legendary-powers.md), [campaign checks](docs/campaign-audit.md), [combat meter](docs/combat-meter.md) |
| `db/` | PostgreSQL initialization schema (`db/initdb/dump.sql`) |

## Code quality standards

### English only

All code must be written in English: identifiers, file and class names, `#region` labels, log messages, tests, and comments.

### Minimal, high-signal comments

Keep comments rare and high-value:

- Do **not** add comments that narrate what the code already says.
- Do **not** add boilerplate XML doc comments (`/// <summary>...</summary>`) or decorative divider banners.
- Never commit commented-out dead code — Git preserves history.
- **Do** add a brief `//` comment when explaining a non-obvious invariant that cannot be inferred from the code alone: 2.8.0 client binary/protocol quirks, wire field layouts, lock ordering or thread-safety rules, or surprising game-data traps.

### Zero warnings

Keep `src/Blizzless-D3.sln` and every project under `tests/` building with **0 warnings** in Release configuration. Fix unused variables/fields, obsolete APIs, and member-hiding issues rather than suppressing them (except generated protobuf code in `BZNET.csproj`).

### Formatting

Follow [`.editorconfig`](.editorconfig):

- UTF-8 encoding, LF line endings, final newline, no trailing whitespace
- 4 spaces for C# and Python; 2 spaces for XML, `.csproj`, JSON, YAML, and shell scripts

## Testing

Run these from the server checkout on Linux with Bash, Python 3, ShellCheck, the .NET 10 SDK and the build prerequisites above.

| Command | What it verifies |
| --- | --- |
| `tools/check.sh fast` (default) | Lint, campaign audit tests, Release build with warnings as errors, the offline regression suites, `TlaCs` and `FormalProofs`. No game files, Docker or database |
| `tools/check.sh ci` | `fast`, plus the database script, migration, Cube reload and REST login on a private PostgreSQL 17 container. GitHub runs this on every pull request, plus TLC through `tools/tla-check.sh` |
| `tools/check.sh play /path/to/DiabloIII [SCENARIO ...]` | `ci`, plus bots that play over TCP with your game data: the default suite, or the scenarios you name |
| `tools/check.sh full /path/to/DiabloIII` | `ci`, plus every scenario. Run before a release |

The game path defaults to `D3_GAME_DIR` or `../game`. `CHECK_TRACES=1` replays live traces against the formal models, and `CHECK_TIMINGS=1` reports slow update locks. [HeadlessPlay](tests/HeadlessPlay/README.md) lists the scenarios and how to add one; [campaign checks](docs/campaign-audit.md) has the act-long runs for quest changes.

For bug fixes, reproduce the failure first. Keep the expected outcome independent of the implementation. A passing run after a failure needs an explanation. Include the failing case, seed when applicable, and final commands in the PR.

## Pull requests

1. Branch from `dev` (or open an issue first to discuss larger architectural changes).
2. Keep pull requests focused on one bug fix or feature.
3. Add or extend a regression test (`HeadlessPlay`, `CombatRegression`, `CubeRegression`, or `tools/campaign-audit`) for bug fixes and new protocol/gameplay behavior.
4. Run the offline test suite and relevant game-data checks before opening the PR, and note in the PR description what you verified.
5. Update `CHANGELOG.md` (and `docs/` files such as `docs/client-message-coverage.md` or `docs/bgs-coverage.md` when protocol coverage changes).
   Write patch notes for players, in plain words: what they will notice in the game, not how the code changed. Leave out class names, ids and internals, and link the issue or PR for details. Keep developer-only changes to a short section at the end.
6. Add before/after screenshots or a short clip, strongly preferred for anything a player can see. Drag them into the PR description rather than committing them.
7. Never commit Diablo III game files, CASC extracts, certificates, or credentials.

The `pr-policy` check reads the description and the file list within seconds of opening the PR. For pull requests from forks it fails when `src/` changes without a test, when the description doesn't name the `tools/check.sh` mode you ran, or when it asks operators to run `ALTER TABLE`. Editing the description reruns it. When a change really can't be tested, explain why and a maintainer can add the `policy-exempt` label.

## License

Contributions are licensed under [AGPL-3.0](LICENSE).
