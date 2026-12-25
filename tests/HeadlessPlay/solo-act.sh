#!/usr/bin/env bash
# One act from its first quest to the next act's, by the autoplay bot with the playthrough detectors on.
# Keep the console small. Detailed movement, server events and per-step timings go to disk.
set -euo pipefail
# SOLO_STALL: seconds without quest progress before the run gives up (default 600: Act II's 57337/35 search takes up to 245 s).
# Without --publish it runs on its own disposable PostgreSQL 17 container (removed on exit), as tools/check.sh does.
usage="usage: solo-act.sh ACT(1-5) NEW_DIRECTORY --game DIR [--publish DIR] [--db NAME] [--port PORT]"
act=${1:?$usage}
out=${2:?$usage}
shift 2
# The act's game act, where the run ends (the next act's first quest; 0: the campaign's end, also for Act IV, whose last
# quest 114901 leads to no other: Act V is started from the menu), and a hero level with gear
# that gets through it (the bot is invulnerable and monsters scale with the hero).
case $act in
    1) game_act=0 until=80322 extra=() ;;
    2) game_act=100 until=93595 extra=(--autoplay-level 20 --autoplay-gear) ;;
    3) game_act=200 until=112498 extra=(--autoplay-level 35 --autoplay-gear) ;;
    4) game_act=300 until=0 extra=(--autoplay-level 45 --autoplay-gear) ;;
    5) game_act=400 until=0 extra=(--autoplay-level 60 --autoplay-gear) ;;
    *) echo "$usage" >&2; exit 2 ;;
esac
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
echo "Solo act $act. Follow progress in $out/report.md"
status=0
"$dotnet" "$bin/HeadlessPlay.dll" --db "diiis_solo_$$" "$@" --act "$game_act" --autoplay-bots 1 \
    --autoplay-fast --autoplay-until "$until" "${extra[@]}" --autoplay-stall "${SOLO_STALL:-600}" --autoplay-report "$out/report.md" \
    --campaign-trace "$out/trace.jsonl" --log "$out/server.log" autoplay >"$out/run.log" 2>&1 || status=$?
if [[ ! -s "$out/report.md" ]]; then tail -10 "$out/run.log"; exit 1; fi
awk '/^OK / {split($2,a,"/"); steps++; if (++seen[a[1]]==1) quests++}
     /^DONE|^STALL|^FINDING/ {print}
     /^FINDING/ {findings++}
     END {print quests+0,"quests,",steps+0,"transitions,",findings+0,"playthrough findings"}' "$out/report.md"
if ! grep -q '^DONE ' "$out/report.md"; then
    tail -5 "$out/run.log"
    status=1
fi
if [[ $act == 1 ]]; then
    python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/trace.jsonl" \
        --require 72095/28 --require 72095/43 --require 72095/11 --require 72095/15 --require 72095/19 \
        >"$out/audit.log" 2>&1 || status=1
else
    python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/trace.jsonl" >"$out/audit.log" 2>&1 || status=1
fi
tail -6 "$out/audit.log"
exit "$status"
