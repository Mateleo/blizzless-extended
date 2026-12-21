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

## Isolated real clients

On a Linux host with the prepared game, Wine prefix and server publish,
set `D3OFFLINE_ROOT` to the absolute outer workspace path. Set `D3_PUBLISH`
to the absolute publish directory of the build under test. By default it
uses the outer workspace's server/publish, which may predate your edits.
Run `tools/client-harness/isolated-client` for a main-screen smoke check or
`tools/client-harness/isolated-client bash -ec 'ss -ltn | grep 1119 && swaymsg -t get_outputs'`
to run a command inside the session. Use absolute paths for external scripts
and saved artifacts. The callback starts in the disposable session directory
(`D3_SESSION`). Its exit status determines success. A main screen alone does
not verify account authentication.

Each invocation owns its network, process and mount namespaces, loopback
hosts file, PostgreSQL container, Sway display, prefix and mutable client
files. The shared archive view allows writable opens but reads the original
archives through read-only descriptors. Run multiple invocations concurrently.
Do not use the outer d3down for these sessions. The launcher tears them down
when the callback exits. Use trusted callbacks only. Namespaces isolate test
resources but the host user's files remain accessible.

Requires Docker, Linux user namespaces, FUSE 3 with development headers,
a C compiler, Sway, a working Wayland GPU, and GE Proton (set `GE_PROTON`
to override the local default). On Debian without system headers, run
`apt download libfuse3-dev` in a temporary directory, then
`dpkg-deb -x libfuse3-dev*.deb "${XDG_CACHE_HOME:-$HOME/.cache}/d3offline/fuse-dev"`.

## Formal verification

Use `CHECK_TRACES=1 tools/check.sh play /absolute/path/to/game smoke inventory`
to replay actual server transitions. Replay checks each recorded instance
for continuity, invariants and legal actions. Live inventory dimensions and
resize counts have separate runtime checks. The generated grid spec still
explores a 3 by 2 grid. A scenario only exercises the models it touches.
CI cross-checks the generated specs with a checksum-pinned TLC release.
Use `TLA2TOOLS_JAR=/absolute/path/to/tla2tools.jar tools/tla-check.sh` locally.

For the two-player Act I quest transition, run
`CHECK_TIMINGS=1 tools/check.sh play /absolute/path/to/game act1handoff`.
This starts at quest 72095 step 32 and checks that each client receives
exactly one objective for quest 72221 step 41. Use `act1cain` to cover the
entire rescue. Timing output includes slow message handlers and tick phases.
