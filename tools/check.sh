#!/usr/bin/env bash
set -Eeuo pipefail
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
mode=${1:-fast}
case "$mode" in
  fast|ci) ;;
  play) game=$(realpath "${2:-${D3_GAME_DIR:-../game}}")
    [[ -f "$game/.build.info" ]] || { echo "Missing game data in $game" >&2; exit 2; } ;;
  *) echo "usage: tools/check.sh [fast|ci|play [GAME_DIR]]" >&2; exit 2 ;;
esac
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND. Reproduce with tools/check.sh $mode" >&2' ERR

echo "Linting shell and Python harnesses"
shellcheck -S warning play.sh tools/*.sh tools/client-harness/{d3auto,d3c,d3follow,d3redeploy} tests/HeadlessPlay/*.sh
python3 -m py_compile tools/client-harness/{*.py,d3pilot}
python3 -m unittest discover -s tools/client-harness -v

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
unset DIIIS_DB_HOST DIIIS_STORAGE_ROOT DIIIS_STORAGE_GAMEDATAPATH DIIIS_GAMESERVER_PORT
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
headless() {
  timeout 10m dotnet "$tmp/headless/HeadlessPlay.dll" --publish "$tmp" --port "$((24000 + $$ % 2000 * 3))" --fresh "$@"
}
headless login
if [[ "$mode" == play ]]; then
  headless --game "$game" smoke party rejoin full logout combat inventory crafting vendor hardcore questresume rifts
fi
