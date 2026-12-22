#!/usr/bin/env bash
# Keep the console small. Detailed movement, server events and per-step timings go to disk.
set -euo pipefail
# Without --publish it runs on its own disposable PostgreSQL 17 container (removed on exit), as tools/check.sh does.
out=${1:?usage: solo-act1.sh NEW_DIRECTORY --game DIR [--publish DIR] [--db NAME] [--port PORT]}
shift
mkdir -- "$out"
root=$(cd "$(dirname "$0")/../.." && pwd)
dotnet=${DOTNET:-dotnet}
if ! command -v "$dotnet" >/dev/null; then dotnet="$HOME/.dotnet/dotnet"; fi
bin=$(mktemp -d)
container=
trap 'rm -rf -- "$bin"; if [[ -n $container ]]; then docker rm -f "$container" >/dev/null 2>&1 || true; fi' EXIT
if [[ " $* " != *" --publish "* ]]; then
    password=$(cat /proc/sys/kernel/random/uuid)
    container=$(docker run --rm -d --tmpfs /var/lib/postgresql/data -p 127.0.0.1::5432 -e POSTGRES_PASSWORD="$password" postgres:17)
    port=$(docker port "$container" 5432/tcp)
    timeout 60 docker exec "$container" sh -c 'until pg_isready -q -h 127.0.0.1 -U postgres; do sleep 0.2; done'
    docker exec -i "$container" psql -q -v ON_ERROR_STOP=1 -U postgres < "$root/db/initdb/dump.sql" >/dev/null
    cp "$root"/src/DiIiS-NA/{config.ini,config.mods.json} "$out/"
    for db in Account Worlds; do
        database=postgres
        if [[ $db == Worlds ]]; then database=worlds; fi
        sed -E "s|Server=[^<]+|Server=127.0.0.1;Port=${port##*:};Database=$database;User ID=postgres;Password=$password|" \
            "$root/src/DiIiS-NA/database.$db.config" > "$out/database.$db.config"
    done
    set -- --publish "$out" "$@"
fi
"$dotnet" build "$root/tests/HeadlessPlay" -c Release -o "$bin" >"$out/build.log" 2>&1 || {
    tail -10 "$out/build.log"; exit 1;
}
echo "Solo Act I. Follow progress in $out/report.md"
status=0
"$dotnet" "$bin/HeadlessPlay.dll" --db "diiis_solo_$$" "$@" --act 0 --autoplay-bots 1 \
    --autoplay-fast --autoplay-until 80322 --autoplay-stall 240 --autoplay-report "$out/report.md" \
    --campaign-trace "$out/trace.jsonl" --log "$out/server.log" autoplay >"$out/run.log" 2>&1 || status=$?
if [[ ! -s "$out/report.md" ]]; then tail -10 "$out/run.log"; exit 1; fi
awk '/^OK / {split($2,a,"/"); steps++; if (++seen[a[1]]==1) quests++}
     /^DONE|^STALL/ {print}
     END {print quests+0,"quests,",steps+0,"transitions"}' "$out/report.md"
if ! grep -q '^DONE reached quest 80322 ' "$out/report.md"; then
    tail -5 "$out/run.log"
    status=1
fi
python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/trace.jsonl" \
    --require 72095/28 --require 72095/43 --require 72095/11 --require 72095/15 --require 72095/19 \
    >"$out/audit.log" 2>&1 || status=1
tail -6 "$out/audit.log"
exit "$status"
