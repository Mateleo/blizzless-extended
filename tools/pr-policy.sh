#!/usr/bin/env bash
# Checks a pull request's description and file list. Usage: tools/pr-policy.sh PR_NUMBER [OWNER/REPO]
# Blocks pull requests from forks only; branches of the repository itself get warnings.
# The policy-exempt label turns blockers into warnings.
set -Eeuo pipefail
number=${1:?usage: tools/pr-policy.sh PR_NUMBER [OWNER/REPO]}
repo=${2:-${GITHUB_REPOSITORY:-Mateleo/blizzless-extended}}

pr=$(gh api "repos/$repo/pulls/$number")
files=$(gh api --paginate "repos/$repo/pulls/$number/files" --jq '.[].filename')
field() { jq -r "$1" <<< "$pr"; }
base=$(field .base.ref)
head=$(field .head.ref)
head_repo=$(field '.head.repo.full_name // "deleted"')
count=$(field .changed_files)
lines=$(field '.additions + .deletions')
body=$(field '.body // ""')

failed=0
summary=${GITHUB_STEP_SUMMARY:-/dev/null}
warn() { echo "::warning::$1"; echo "- Warning: $1" >> "$summary"; }
block() { failed=1; echo "::error::$1"; echo "- **Blocked:** $1" >> "$summary"; }
echo "### $base <- $head: $count file(s), $lines changed lines" | tee -a "$summary"

if [[ "$base" == main ]] && ! [[ "$head_repo" == "$repo" && "$head" =~ ^(dev|hotfix/.*|release/.*)$ ]]; then
  block "Target 'dev'. Only 'dev', 'release/*' and maintainer 'hotfix/*' branches go to 'main'."
fi
if (( count > 15 || lines > 600 )); then
  warn "Large pull request. Split unrelated changes into separate ones."
fi

require=block
if [[ "$head_repo" == "$repo" ]] || field '.labels[].name' | grep -qx policy-exempt; then require=warn; fi

if grep -q '^src/' <<< "$files"; then
  if ! grep -qE '^(tests|tools/campaign-audit)/' <<< "$files"; then
    $require "src/ changed without a regression test. Add one that fails on dev and passes here (tests/ has offline and bot suites). If it cannot be tested, say why and ask for the policy-exempt label."
  fi
  if ! grep -F 'check.sh' <<< "$body" | grep -qvE '^\s*[-*] \[ \]'; then
    $require "The description does not say which tools/check.sh mode you ran. A successful build is not a test run; use the pull request template."
  fi
  if [[ "$head_repo" != "$repo" ]] && ! grep -qiE '!\[|<img|<video|user-attachments|\.(png|jpe?g|gif|webp|mp4|webm)' <<< "$body"; then
    warn "No before/after screenshots or clip. They are strongly preferred for anything a player can see; drag them into the description."
  fi
fi
if grep -qiE 'ALTER[[:space:]]+TABLE' <<< "$body"; then
  $require "Remove the manual ALTER TABLE step. The server adds mapped columns at startup; put .Not.Nullable().Default(\"...\") in the mapper instead."
fi
exit "$failed"
