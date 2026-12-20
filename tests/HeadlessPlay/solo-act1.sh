#!/usr/bin/env bash
# Keep the console small. Detailed movement, server events and per-step timings go to disk.
set -euo pipefail
out=${1:?usage: solo-act1.sh NEW_DIRECTORY --publish DIR --game DIR [--db NAME] [--port PORT]}
shift
mkdir -- "$out"
root=$(cd "$(dirname "$0")/../.." && pwd)
dotnet=${DOTNET:-dotnet}
if ! command -v "$dotnet" >/dev/null; then dotnet="$HOME/.dotnet/dotnet"; fi
bin=$(mktemp -d)
trap 'rm -rf -- "$bin"' EXIT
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
python3 "$root/tools/client-harness/campaign_audit.py" "$out/trace.jsonl" \
    --require 72095/28 --require 72095/43 --require 72095/11 --require 72095/15 --require 72095/19 \
    >"$out/audit.log" 2>&1 || status=1
tail -6 "$out/audit.log"
exit "$status"
