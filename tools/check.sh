#!/usr/bin/env bash
set -Eeuo pipefail
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
mode=${1:-fast}
# Config reads arbitrary DIIIS_SECTION_KEY overrides. Use only the test configuration.
for key in "${!DIIIS_@}"; do unset "$key"; done
case "$mode" in
  fast|ci) ;;
  play)
    scenarios=("${@:3}")
    for scenario in "${scenarios[@]}"; do
      [[ "$scenario" =~ ^[[:alnum:]_]+$ ]] || { echo "Expected a scenario name, got $scenario" >&2; exit 2; }
    done
    if (( ! ${#scenarios[@]} )); then
      scenarios=(smoke party rejoin full logout combat inventory crafting vendor hardcore questresume rifts act1conv act1handoff waypoints northgate portaldest westmgate healers barkoverlap barklength detectors)
    fi
    game=$(realpath "${2:-${D3_GAME_DIR:-../game}}")
    [[ -f "$game/.build.info" ]] || { echo "Missing game data in $game" >&2; exit 2; } ;;
  full)
    game=$(realpath "${2:-${D3_GAME_DIR:-../game}}")
    [[ -f "$game/.build.info" ]] || { echo "Missing game data in $game" >&2; exit 2; } ;;
  *) echo "usage: tools/check.sh [fast|ci|play [GAME_DIR [SCENARIO ...]]|full [GAME_DIR]]" >&2; exit 2 ;;
esac
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND. Reproduce with tools/check.sh $mode" >&2' ERR

echo "Checking source guards"
tools/source-guards.sh

echo "Linting shell and Python harnesses"
shellcheck -S warning play.sh tools/*.sh tests/HeadlessPlay/*.sh .githooks/*
python3 -m py_compile tools/campaign-audit/*.py
python3 -m unittest discover -s tools/campaign-audit -v

# Unix-domain sockets used by the meter must fit Linux sun_path.
TMPDIR=${TMPDIR:-/tmp}
if (( ${#TMPDIR} > 32 )); then export TMPDIR=/tmp; fi
tmp=$(mktemp -d)
cleanup() {
  # A timeout forwards TERM to its whole process group. Check the command before
  # signalling a saved PID, which may have been reused after a worker exited.
  local file pid
  for file in "$tmp"/*/timeout.pid; do
    [[ -s $file ]] || continue
    pid=$(<"$file")
    if [[ $pid =~ ^[0-9]+$ ]] && grep -Fzxq "${file%/*}/headless/HeadlessPlay.dll" "/proc/$pid/cmdline" 2>/dev/null; then
      kill -TERM "$pid" 2>/dev/null || true
    fi
  done
  local cid
  for file in "$tmp"/*/container.id; do
    [[ -s $file ]] || continue
    cid=$(<"$file")
    docker rm -f "$cid" >/dev/null 2>&1 || true
  done
  rm -rf "$tmp"
}
trap cleanup EXIT
# SIGKILL bypasses EXIT. An independent observer owns the same private run directory.
if [[ $mode != fast ]]; then
  ( trap "" HUP INT TERM; tail --pid="$$" -f /dev/null; if [[ -d $tmp ]]; then cleanup; fi ) &
  disown "$!"
fi

build() { nice -n 10 dotnet build "$@" -c Release -warnaserror --nologo -v quiet -m:"${CHECK_BUILD_JOBS:-4}" --disable-build-servers; }
build tests/Blizzless-Tests.sln
echo "Running TlaCs self-test"
dotnet run --project tests/TlaCs -c Release --no-build -- self-test
for suite in LoggingRegression CascStructOffsets CombatRegression CubeRegression FormalProofs; do
  echo "Running $suite"
  dotnet run --project "tests/$suite" -c Release --no-build
done
if [[ "$mode" == fast ]]; then exit 0; fi

start_isolated_env() {
  local workdir=$1
  mkdir -p "$workdir"
  cp -a tests/HeadlessPlay/bin/Release/net10.0/linux-x64 "$workdir/headless"
  local password container port
  # Docker writes the ID even if the shell dies before command substitution returns.
  password=$(cat /proc/sys/kernel/random/uuid)
  container=$(docker run --rm -d --cidfile "$workdir/container.id" --tmpfs /var/lib/postgresql/data -p 127.0.0.1::5432 -e POSTGRES_PASSWORD="$password" postgres:17)
  port=$(docker port "$container" 5432/tcp)
  timeout 60 docker exec "$container" sh -c 'until pg_isready -q -h 127.0.0.1 -U postgres; do sleep 0.2; done'
  docker exec -i "$container" psql -q -v ON_ERROR_STOP=1 -U postgres < db/initdb/dump.sql >/dev/null
  cp src/DiIiS-NA/{config.ini,config.mods.json} "$workdir/"
  local db database connection
  for db in Account Worlds; do
    database=postgres
    if [[ "$db" == Worlds ]]; then database=worlds; fi
    connection="Server=127.0.0.1;Port=${port##*:};Database=$database;User ID=postgres;Password=$password"
    sed -E "s|Server=[^<]+|$connection|" "src/DiIiS-NA/database.$db.config" > "$workdir/database.$db.config"
    grep -Fq "$connection" "$workdir/database.$db.config" || { echo "Failed to isolate $db database" >&2; exit 1; }
  done
}

run_headless_slot() {
  local workdir=$1 slot_seed=$2
  shift 2
  local attempt base lock_fd
  for ((attempt=0; attempt<2000; attempt++)); do
    base=$((24000 + (slot_seed + attempt) % 2000 * 4))
    exec {lock_fd}>>"/tmp/diiis-$UID-$base.lock"
    if flock -n "$lock_fd"; then break; fi
    exec {lock_fd}>&-
  done
  (( attempt < 2000 )) || { echo "No free HeadlessPlay slots" >&2; exit 1; }
  local status=0
  timeout -k 5s 40m dotnet "$workdir/headless/HeadlessPlay.dll" --publish "$workdir" --port "$base" --fresh "$@" >"$workdir/run.log" 2>&1 &
  local child=$!
  echo "$child" > "$workdir/timeout.pid"
  wait "$child" || status=$?
  rm -f "$workdir/timeout.pid"
  exec {lock_fd}>&-
  if (( status != 0 )); then
    cat "$workdir/run.log" >&2
    return "$status"
  fi
  if [[ ${CHECK_TIMINGS:-0} == 1 ]]; then
    grep -E "held the update lock|more than Game.UpdateFrequency" "$workdir/logs/headless.log" || true
  fi
  grep -E 'scenario .* passed in |ALL PASSED' "$workdir/run.log" || cat "$workdir/run.log"
}

echo "Starting isolated PostgreSQL 17"
start_isolated_env "$tmp/main"
dotnet run --project tests/CubeRegression -c Release --no-build -- \
  --only="isolated database" --database-config="$tmp/main/database.Account.config"
run_headless_slot "$tmp/main" $$ login

if [[ "$mode" == play ]]; then
  if [[ ${CHECK_TRACES:-0} == 1 ]]; then export DIIIS_TLA_TRACE="$tmp/main/traces"; fi
  run_headless_slot "$tmp/main" $$ --game "$game" "${scenarios[@]}"
  if [[ ${CHECK_TRACES:-0} == 1 ]]; then
    dotnet run --project tests/FormalProofs -c Release --no-build -- --replay-live "$tmp/main/traces"
  fi
elif [[ "$mode" == full ]]; then
  jobs=${CHECK_JOBS:-2}
  [[ "$jobs" =~ ^[1-9][0-9]*$ ]] || { echo "CHECK_JOBS must be a positive integer, got $jobs" >&2; exit 2; }
  if (( jobs > 4 )); then jobs=4; fi

  mapfile -t all_scenarios < <(grep -oE '^\s*\["[a-z0-9]+"\] =' tests/HeadlessPlay/Scenarios.cs | grep -oE '[a-z0-9]+')
  multi_ref=(smoke party rejoin itemcmd)
  multi=()
  single=()
  for s in "${all_scenarios[@]}"; do
    case "$s" in assets|autoplay|login) continue ;; esac
    if printf '%s\n' "${multi_ref[@]}" | grep -qx "$s"; then
      multi+=("$s")
    else
      single+=("$s")
    fi
  done

  echo "Running full HeadlessPlay suite (${#multi[@]} multi-bot + ${#single[@]} single-bot scenarios) across $jobs parallel worker(s)"
  pids=()
  worker_dirs=()
  for ((w=0; w<jobs; w++)); do
    wdir="$tmp/w$w"
    worker_dirs+=("$wdir")
    if (( w > 0 )); then
      start_isolated_env "$wdir"
    else
      wdir="$tmp/main"
      worker_dirs[0]="$wdir"
    fi
    slice=()
    for ((i=w; i<${#single[@]}; i+=jobs)); do
      slice+=("${single[$i]}")
    done
    (
      set -Eeuo pipefail
      if [[ ${CHECK_TRACES:-0} == 1 ]]; then export DIIIS_TLA_TRACE="$wdir/traces"; fi
      if (( w == 0 && ${#multi[@]} > 0 )); then
        run_headless_slot "$wdir" $(($$ + w * 97)) --game "$game" --bots 2 "${multi[@]}"
      fi
      if (( ${#slice[@]} > 0 )); then
        run_headless_slot "$wdir" $(($$ + w * 97 + 13)) --game "$game" "${slice[@]}"
      fi
      if [[ ${CHECK_TRACES:-0} == 1 && -d "$wdir/traces" ]]; then
        dotnet run --project tests/FormalProofs -c Release --no-build -- --replay-live "$wdir/traces"
      fi
    ) >"$wdir/worker.out" 2>&1 &
    pids+=($!)
  done

  failed=0
  for ((w=0; w<jobs; w++)); do
    if ! wait "${pids[$w]}"; then
      failed=1
      echo "=== Worker $w FAILED ===" >&2
      cat "${worker_dirs[$w]}/worker.out" >&2
    else
      echo "=== Worker $w PASSED ==="
      cat "${worker_dirs[$w]}/worker.out"
    fi
  done
  (( failed == 0 )) || exit 1
fi
