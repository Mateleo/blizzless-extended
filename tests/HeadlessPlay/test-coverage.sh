#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

# A failed assertion still counts as a run. A crash between start and result does not.
one=$'[00:00:00] === scenario one ===\n[00:00:01] scenario one passed in 1 ms'
two=$'[00:00:00] === scenario two ===\n[00:00:01] scenario two failed in 1 ms'
check() {
  awk -f coverage.awk <(printf '%s\n' one two) <(echo "$one") <(printf '%s\n' "$@")
}
check "$two"
if report=$(check "$one" '[00:00:01] === scenario extra ==='); then exit 1; fi
grep -qx 'Never ran: two' <<<"$report"
grep -qx 'Duplicate scenario: one' <<<"$report"
grep -qx 'Unexpected scenario: extra' <<<"$report"
if report=$(check '[00:00:01] === scenario two ==='); then exit 1; fi
grep -qx 'Did not finish: two' <<<"$report"
