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
# Another build must not overwrite live assemblies or the test server's config.
bin=$(mktemp -d)
trap 'rm -rf -- "$bin"' EXIT
"$dotnet" build "$root/tests/HeadlessPlay" -c Release -v quiet -o "$bin"
python3 "$root/tools/campaign-audit/campaign_audit.py" "$out/campaign.jsonl" --all-acts --headless \
    "$dotnet" "$bin/HeadlessPlay.dll" \
    --log "$out/server.log" "$@" adria escorts smoke party rejoin questresume questmarkers campaignreset \
    2>&1 | tee "$out/results.log"
