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
      scenarios=(smoke party rejoin full logout combat inventory crafting vendor hardcore questresume rifts act1conv act1handoff)
    fi
    game=$(realpath "${2:-${D3_GAME_DIR:-../game}}")
    [[ -f "$game/.build.info" ]] || { echo "Missing game data in $game" >&2; exit 2; } ;;
  *) echo "usage: tools/check.sh [fast|ci|play [GAME_DIR [SCENARIO ...]]]" >&2; exit 2 ;;
esac
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND. Reproduce with tools/check.sh $mode" >&2' ERR

echo "Linting shell and Python harnesses"
shellcheck -S warning play.sh tools/*.sh tools/client-harness/{isolated-client,d3auto,d3c,d3follow,d3redeploy} tests/HeadlessPlay/*.sh
python3 -m py_compile tools/client-harness/{*.py,d3pilot}
python3 -m unittest discover -s tools/client-harness -v

# Unix-domain sockets used by the meter must fit Linux sun_path.
TMPDIR=${TMPDIR:-/tmp}
if (( ${#TMPDIR} > 32 )); then export TMPDIR=/tmp; fi
tmp=$(mktemp -d)
container=
cleanup() {
  if [[ -n "$container" ]]; then docker rm -f "$container" >/dev/null; fi
  rm -rf "$tmp"
}
trap cleanup EXIT
build() { dotnet build "$@" -c Release -warnaserror --nologo -v quiet; }
build tests/Blizzless-Tests.sln
echo "Running TlaCs self-test"
dotnet run --project tests/TlaCs -c Release --no-build -- self-test
for suite in LoggingRegression CascStructOffsets CombatRegression CubeRegression FormalProofs; do
  echo "Running $suite"
  dotnet run --project "tests/$suite" -c Release --no-build
done
if [[ "$mode" == fast ]]; then exit 0; fi

echo "Starting isolated PostgreSQL 17"
cp -a tests/HeadlessPlay/bin/Release/net10.0/linux-x64 "$tmp/headless"
password=$(cat /proc/sys/kernel/random/uuid)
container=$(docker run --rm -d --tmpfs /var/lib/postgresql/data -p 127.0.0.1::5432 -e POSTGRES_PASSWORD="$password" postgres:17)
port=$(docker port "$container" 5432/tcp)
timeout 60 docker exec "$container" sh -c 'until pg_isready -q -h 127.0.0.1 -U postgres; do sleep 0.2; done'
docker exec -i "$container" psql -q -v ON_ERROR_STOP=1 -U postgres < db/initdb/dump.sql >/dev/null
cp src/DiIiS-NA/{config.ini,config.mods.json} "$tmp/"
for db in Account Worlds; do
  database=postgres
  if [[ "$db" == Worlds ]]; then database=worlds; fi
  connection="Server=127.0.0.1;Port=${port##*:};Database=$database;User ID=postgres;Password=$password"
  sed -E "s|Server=[^<]+|$connection|" "src/DiIiS-NA/database.$db.config" > "$tmp/database.$db.config"
  grep -Fq "$connection" "$tmp/database.$db.config" || { echo "Failed to isolate $db database" >&2; exit 1; }
done
dotnet run --project tests/CubeRegression -c Release --no-build -- \
  --only="isolated database" --database-config="$tmp/database.Account.config"
# Reserve four ports per worker (login uses +2 and depot uses +3).
for ((attempt=0; attempt<2000; attempt++)); do
  base=$((24000 + ($$ + attempt) % 2000 * 4))
  exec 9>>"/tmp/diiis-$UID-$base.lock"
  if flock -n 9; then break; fi
done
(( attempt < 2000 )) || { echo "No free HeadlessPlay slots" >&2; exit 1; }
headless() {
  local status
  timeout 10m dotnet "$tmp/headless/HeadlessPlay.dll" --publish "$tmp" --port "$base" --fresh "$@" >"$tmp/run.log" 2>&1 || {
    status=$?
    cat "$tmp/run.log" >&2
    return "$status"
  }
  if [[ ${CHECK_TIMINGS:-0} == 1 ]]; then
    grep -E "held the update lock|more than Game.UpdateFrequency" "$tmp/logs/headless.log" || true
  fi
  grep -E 'scenario .* passed in |ALL PASSED' "$tmp/run.log" || cat "$tmp/run.log"
}
headless login
if [[ "$mode" == play ]]; then
  if [[ ${CHECK_TRACES:-0} == 1 ]]; then export DIIIS_TLA_TRACE="$tmp/traces"; fi
  headless --game "$game" "${scenarios[@]}"
  if [[ ${CHECK_TRACES:-0} == 1 ]]; then
    dotnet run --project tests/FormalProofs -c Release --no-build -- --replay-live "$tmp/traces"
  fi
fi
