#!/usr/bin/env bash
# Run from any directory. The output directory must be new so a previous run
# cannot supply evidence for a failed or missing scenario.
set -euo pipefail
out=${1:?usage: campaign-gate.sh NEW_DIRECTORY --publish DIR --game DIR [HeadlessPlay options]}
shift
mkdir -- "$out"
root=$(cd "$(dirname "$0")/../.." && pwd)
dotnet=${DOTNET:-dotnet}
if ! command -v "$dotnet" >/dev/null; then dotnet="$HOME/.dotnet/dotnet"; fi
"$dotnet" build "$root/tests/HeadlessPlay" -c Release -v quiet
python3 "$root/tools/client-harness/campaign_audit.py" "$out/campaign.jsonl" --all-acts --headless \
    "$dotnet" "$root/tests/HeadlessPlay/bin/Release/net10.0/linux-x64/HeadlessPlay.dll" \
    --log "$out/server.log" "$@" adria escorts smoke party rejoin questresume questmarkers campaignreset \
    2>&1 | tee "$out/results.log"
