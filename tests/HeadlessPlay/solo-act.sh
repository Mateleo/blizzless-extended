#!/usr/bin/env bash
# One act from its first quest to the next act's, by the autoplay bot with the playthrough detectors on.
# Keep the console small. Detailed movement, server events and per-step timings go to disk.
set -euo pipefail
# SOLO_STALL: seconds without quest progress before the run gives up (default 600: Act II's 57337/35 search takes up to 245 s).
# Without --publish it runs on its own disposable PostgreSQL 17 container (removed on exit), as tools/check.sh does.
# Without --bin it builds HeadlessPlay once per content fingerprint into tests/HeadlessPlay/bin/solo-cache/<fp>
# under a per-repo flock, with bounded MSBuild parallelism (SOLO_BUILD_JOBS, default 4).
usage="usage: solo-act.sh ACT(1-5) NEW_DIRECTORY --game DIR [--publish DIR] [--bin DIR] [--db NAME] [--port PORT]"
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

bin=""
forward=()
while (( $# > 0 )); do
    case $1 in
        --bin)
            (( $# >= 2 )) || { echo "$usage" >&2; exit 2; }
            bin=$2
            shift 2 ;;
        *)
            forward+=("$1")
            shift ;;
    esac
done
set -- "${forward[@]}"

mkdir -- "$out"
root=$(cd "$(dirname "$0")/../.." && pwd)
dotnet=${DOTNET:-dotnet}
if ! command -v "$dotnet" >/dev/null; then dotnet="$HOME/.dotnet/dotnet"; fi
tmp_bin=
container=
trap 'if [[ -n $tmp_bin ]]; then rm -rf -- "$tmp_bin"; fi; if [[ -n $container ]]; then docker rm -f "$container" >/dev/null 2>&1 || true; fi' EXIT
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

if [[ -z $bin ]]; then
    cache_root="$root/tests/HeadlessPlay/bin/solo-cache"
    mkdir -p "$cache_root"
    lock_file="$root/.solo-act-build.lock"
    exec {lk}>"$lock_file"
    flock "$lk"
    fp=$(
        {
            git -C "$root" rev-parse HEAD 2>/dev/null || echo "nogit"
            git -C "$root" diff HEAD -- src tests/HeadlessPlay 2>/dev/null || true
            while IFS= read -r rel; do
                [[ -n $rel ]] || continue
                printf 'U:%s\n' "$rel"
                if [[ -f "$root/$rel" ]]; then sha256sum "$root/$rel"; fi
            done < <(git -C "$root" ls-files --others --exclude-standard -- src tests/HeadlessPlay 2>/dev/null | sort || true)
        } | sha256sum | cut -c1-16
    )
    bin="$cache_root/$fp"
    if [[ ! -f "$bin/.ready" || ! -f "$bin/HeadlessPlay.dll" ]]; then
        tmp_bin="$cache_root/.tmp.$$"
        rm -rf -- "$tmp_bin"
        mkdir -p "$tmp_bin"
        nice -n 10 "$dotnet" build "$root/tests/HeadlessPlay" -c Release -o "$tmp_bin" \
            -m:"${SOLO_BUILD_JOBS:-4}" --disable-build-servers >"$out/build.log" 2>&1 || {
            exec {lk}>&-
            tail -10 "$out/build.log"
            exit 1
        }
        printf '%s\n' "$fp" > "$tmp_bin/.ready"
        rm -rf -- "$bin"
        mv "$tmp_bin" "$bin"
        tmp_bin=
        # Keep the 4 newest cached builds.
        while IFS= read -r stale; do
            [[ -n $stale ]] && rm -rf -- "$stale"
        done < <(
            find "$cache_root" -mindepth 1 -maxdepth 1 -type d ! -name '.tmp.*' -printf '%T@ %p\n' 2>/dev/null |
                sort -rn | tail -n +5 | cut -d' ' -f2-
        )
    else
        touch "$bin/.ready"
        printf 'cache hit %s\n' "$fp" >"$out/build.log"
    fi
    exec {lk}>&-
fi

echo "Solo act $act. Follow progress in $out/report.md"
status=0
nice -n 10 "$dotnet" "$bin/HeadlessPlay.dll" --db "diiis_solo_$$" "$@" --act "$game_act" --autoplay-bots 1 \
    --autoplay-fast --autoplay-until "$until" "${extra[@]}" --autoplay-stall "${SOLO_STALL:-600}" --autoplay-report "$out/report.md" \
    --campaign-trace "$out/trace.jsonl" --log "$out/server.log" autoplay >"$out/run.log" 2>&1 || status=$?
if [[ ! -s "$out/report.md" ]]; then tail -10 "$out/run.log"; exit 1; fi
awk '/^OK / {split($2,a,"/"); steps++; if (++seen[a[1]]==1) quests++}
     /^DONE|^STALL|^FINDING|^MOVEMENT/ {print}
     /^FINDING/ {findings++}
     /^MOVEMENT/ {moves++}
     END {print quests+0,"quests,",steps+0,"transitions,",findings+0,"playthrough findings,",moves+0,"movement violations"}' "$out/report.md"
if grep -q '^MOVEMENT ' "$out/report.md"; then
    status=1
fi
if ! grep -q '^DONE ' "$out/report.md"; then
    tail -5 "$out/run.log"
    status=1
fi
audit_bin="${SOLO_AUDIT_BIN:-$root/../tools/blood/bin/audit}"
if [[ -x "$audit_bin" ]]; then
    if [[ $act == 1 ]]; then
        "$audit_bin" trace "$out/trace.jsonl" \
            --require 72095/28 --require 72095/43 --require 72095/11 --require 72095/15 --require 72095/19 \
            >"$out/audit.log" 2>&1 || status=1
    else
        "$audit_bin" trace "$out/trace.jsonl" >"$out/audit.log" 2>&1 || status=1
    fi
elif [[ $act == 1 ]]; then
    python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/trace.jsonl" \
        --require 72095/28 --require 72095/43 --require 72095/11 --require 72095/15 --require 72095/19 \
        >"$out/audit.log" 2>&1 || status=1
else
    python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/trace.jsonl" >"$out/audit.log" 2>&1 || status=1
fi
tail -6 "$out/audit.log"
exit "$status"
