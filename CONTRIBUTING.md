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
| `tests/` | Regression suites (`LoggingRegression`, `CascStructOffsets`, `CombatRegression`, `CubeRegression`) and `HeadlessPlay` |
| `tools/` | Native CascLib build scripts, client launcher scripts, protocol inspection scripts, and `client-harness` campaign audit |
| `docs/` | Protocol, coverage, combat, and campaign audit notes |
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

### Offline checks (no game install or database needed)

These run in GitHub Actions on every pull request:

```sh
dotnet run --project tests/LoggingRegression -c Release
dotnet run --project tests/CascStructOffsets -c Release
python3 -m unittest discover -s tools/client-harness
```

Build the remaining test projects to verify compilation:

```sh
for t in HeadlessPlay CombatRegression CubeRegression; do
  dotnet build "tests/$t" -c Release
done
```

### Game-data and integration tests

With PostgreSQL running and a local Diablo III 2.8.0.99920 install:

```sh
dotnet run --project tests/CombatRegression -c Release
dotnet run --project tests/CubeRegression -c Release
```

Run `HeadlessPlay` scenarios against the real game server over TCP (never touches the live `diiis` or `worlds` databases):

```sh
cd publish
dotnet run --project ../tests/HeadlessPlay -c Release -- \
  --publish . --game /path/to/DiabloIII --fresh smoke party combat
```

For campaign changes, run the campaign regression checks documented in [docs/campaign-audit.md](docs/campaign-audit.md) (`tests/HeadlessPlay/campaign-gate.sh` and `tests/HeadlessPlay/solo-act1.sh`). See [tests/HeadlessPlay/README.md](tests/HeadlessPlay/README.md) for the full list of scenarios and how to add a new one.

## Pull requests

1. Branch from `dev` (or open an issue first to discuss larger architectural changes).
2. Keep pull requests focused on one bug fix or feature.
3. Add or extend a regression test (`HeadlessPlay`, `CombatRegression`, `CubeRegression`, or `tools/client-harness`) for bug fixes and new protocol/gameplay behavior.
4. Run the offline test suite and relevant game-data checks before opening the PR, and note in the PR description what you verified.
5. Update `CHANGELOG.md` (and `docs/` files such as `docs/client-message-coverage.md` or `docs/bgs-coverage.md` when protocol coverage changes).
6. Never commit Diablo III game files, CASC extracts, personal captures/screenshots, certificates, or credentials.

## License

Contributions are licensed under [AGPL-3.0](LICENSE). Please also read [disclaimer.md](disclaimer.md).
