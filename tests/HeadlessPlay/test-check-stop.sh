#!/usr/bin/env bash
# Integration regression. Run from the repository root with a game directory.
set -euo pipefail
export TMPDIR
TMPDIR=$(mktemp -d /tmp/check.XXXXXXXX)
cleanup() {
  if [[ -n ${parent:-} ]]; then kill "$parent" 2>/dev/null || true; fi
  if [[ -n ${child:-} ]]; then kill "$child" 2>/dev/null || true; fi
  if [[ -n ${cid:-} ]]; then docker rm -f "$cid" >/dev/null 2>&1 || true; fi
  rm -rf "$TMPDIR"
}
trap cleanup EXIT
tools/check.sh play "${1:?game directory}" act1 > "$TMPDIR/output" 2>&1 &
parent=$!
# login and the play suite use the same log. Wait for the second boot.
timeout 300 grep -qm1 'ALL PASSED (1 scenarios)' < <(tail --pid="$parent" -n +1 -F "$TMPDIR/output")
dirs=("$TMPDIR"/tmp.*/main)
dir=${dirs[0]}
timeout 60 grep -qm1 '=== scenario act1 ===' < <(tail --pid="$parent" -n +1 -F "$dir/run.log")
child=$(pgrep -f "^timeout .*dotnet $dir/headless/HeadlessPlay.dll ")
cid=$(<"$dir/container.id")
kill -KILL "$parent"
wait "$parent" || true
unset parent
timeout 15 tail --pid="$child" -f /dev/null
if docker inspect "$cid" >/dev/null 2>&1; then
  timeout 15 docker wait "$cid" >/dev/null || ! docker inspect "$cid" >/dev/null 2>&1
fi
! kill -0 "$child" 2>/dev/null || exit 1
[[ -z $(docker ps -q --filter "id=$cid") ]]
