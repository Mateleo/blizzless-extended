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
containers_file="$tmp/containers.list"
: > "$containers_file"
cleanup() {
  if [[ $mode == full ]]; then
    # Stop active timeouts (which forward TERM to their process groups) and docker wait.
    local pid
    while read -r pid; do kill "$pid" 2>/dev/null || true; done < <(jobs -pr)
    wait || true
  fi
  if [[ -f "$containers_file" ]]; then
    while IFS= read -r cid; do
      if [[ -n "$cid" ]]; then docker rm -f "$cid" >/dev/null 2>&1 || true; fi
    done < "$containers_file"
  fi
  rm -rf "$tmp"
}
trap cleanup EXIT
if [[ $mode == full ]]; then trap "exit 143" TERM HUP INT; fi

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
  password=$(cat /proc/sys/kernel/random/uuid)
  container=$(docker run --rm -d --tmpfs /var/lib/postgresql/data -p 127.0.0.1::5432 -e POSTGRES_PASSWORD="$password" postgres:17)
  echo "$container" >> "$containers_file"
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
  echo "$container" > "$workdir/container.id"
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
  if [[ ${1:-} == --worker ]]; then
    shift
    # Keep the port lock across exec. The parent can now stop timeout and its process group.
    exec timeout -k 5s 40m dotnet "$workdir/headless/HeadlessPlay.dll" --publish "$workdir" --port "$base" --fresh "$@"
  fi
  local status=0
  timeout 40m dotnet "$workdir/headless/HeadlessPlay.dll" --publish "$workdir" --port "$base" --fresh "$@" >"$workdir/run.log" 2>&1 || status=$?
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
  tests/HeadlessPlay/test-coverage.sh
  jobs=${CHECK_JOBS:-}
  if [[ -z $jobs ]]; then
    jobs=$(nproc)
    available=$(awk '/^MemAvailable:/ {print int($2 / 4194304)}' /proc/meminfo)
    if (( jobs > available )); then jobs=$available; fi
    if (( jobs < 1 )); then jobs=1; fi
    if (( jobs > 4 )); then jobs=4; fi
  fi
  [[ "$jobs" =~ ^[1-9][0-9]*$ ]] || { echo "CHECK_JOBS must be a positive integer, got $jobs" >&2; exit 2; }
  if (( jobs > 6 )); then jobs=6; fi

  dotnet "tests/HeadlessPlay/bin/Release/net10.0/linux-x64/HeadlessPlay.dll" --list > "$tmp/registry"
  mapfile -t all_scenarios < "$tmp/registry"
  quiet=()
  queue=()
  for s in "${all_scenarios[@]}"; do
    case "$s" in
      assets|autoplay|login) continue ;;
      genstall|affixload|eliteaffixes|revealstress|pilotreach) quiet+=("$s") ;;
      *) queue+=("$s") ;;
    esac
  done
  (( ${#queue[@]} > 0 ))
  printf '%s\n' "${queue[@]}" "${quiet[@]}" > "$tmp/requested"
  # Approximate seconds only affect priority. New scenarios go ahead of short checks.
  awk 'NR==FNR {weight[$1]=$2; next} {print ($1 in weight ? weight[$1] : 45), $1}' \
    tests/HeadlessPlay/durations.txt <(printf '%s\n' "${queue[@]}") | sort -k1,1nr -s | cut -d' ' -f2 > "$tmp/order"
  mapfile -t queue < "$tmp/order"
  mkdir "$tmp/claims"
  echo "Running full HeadlessPlay suite (${#queue[@]} parallel + ${#quiet[@]} isolated scenarios) across $jobs parallel worker(s)"
  dirs=("$tmp/main")
  for ((w=1; w<jobs; w++)); do
    dirs+=("$tmp/w$w")
    start_isolated_env "$tmp/w$w"
  done

  failed=0
  db_failed=0
  run_group() {
    local group=$1 count=$2 w dir pid status log
    shift 2
    local -A workers=() monitors=()
    for ((w=0; w<count; w++)); do
      dir=${dirs[w]}
      docker wait "$(<"$dir/container.id")" >/dev/null &
      monitors[$!]=$w
      (
        if [[ ${CHECK_TRACES:-0} == 1 ]]; then export DIIIS_TLA_TRACE="$dir/traces"; fi
        run_headless_slot "$dir" $(($$ + w * 97)) --worker --game "$game" --bots 2 "$@"
      ) >"$dir/$group.log" 2>&1 &
      workers[$!]=$w
    done
    while (( ${#workers[@]} )); do
      status=0
      wait -n -p pid "${!workers[@]}" "${!monitors[@]}" || status=$?
      if [[ -v monitors[$pid] ]]; then
        echo "Worker ${monitors[$pid]} lost its PostgreSQL container (docker wait ended). Stopping suite." >&2
        failed=1
        db_failed=1
        kill "${!workers[@]}" 2>/dev/null || true
        wait "${!workers[@]}" 2>/dev/null || true
        break
      fi
      w=${workers[$pid]}
      unset 'workers[$pid]'
      dir=${dirs[w]}
      log="$dir/$group.log"
      if (( status )); then
        failed=1
        if (( status == 124 )); then echo "Worker $w reached the 40-minute limit" >&2; fi
        echo "=== Worker $w FAILED (exit $status) ===" >&2
        cat "$log" >&2
      else
        echo "=== Worker $w PASSED ==="
        grep -E 'scenario .* passed in |ALL PASSED' "$log" || cat "$log"
      fi
      if [[ ${CHECK_TIMINGS:-0} == 1 ]]; then
        grep -E "held the update lock|more than Game.UpdateFrequency" "$dir/logs/headless.log" || true
      fi
    done
    kill "${!monitors[@]}" 2>/dev/null || true
    wait "${!monitors[@]}" 2>/dev/null || true
  }

  # All workers support the two-bot scenarios (smoke, party, rejoin and itemcmd).
  run_group parallel "$jobs" --claim-dir "$tmp/claims" "${queue[@]}"
  if (( ! db_failed && ${#quiet[@]} )); then run_group quiet 1 "${quiet[@]}"; fi
  shopt -s nullglob
  awk -f tests/HeadlessPlay/coverage.awk "$tmp/requested" "$tmp"/*/{parallel,quiet}.log || failed=1
  if [[ ${CHECK_TRACES:-0} == 1 ]]; then
    for dir in "${dirs[@]}"; do
      if [[ -d "$dir/traces" ]]; then
        dotnet run --project tests/FormalProofs -c Release --no-build -- --replay-live "$dir/traces" || failed=1
      fi
    done
  fi
  (( failed == 0 )) || exit 1
fi
