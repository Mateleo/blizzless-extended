#!/usr/bin/env bash
# Review and verify a pull request in a disposable git worktree against a base branch.
# Usage: tools/review-pr.sh <PR_NUMBER> [options] [-- <play_scenarios...>]
set -Eeuo pipefail

repo_root=$(cd "$(dirname "$0")/.." && pwd)
cd "$repo_root"

usage() {
  cat <<'EOF' >&2
Usage: tools/review-pr.sh <PR_NUMBER> [options] [-- <play_scenarios...>]

Options:
  --base <ref>         Base branch/ref to test-merge onto (default: dev)
  --remote <name>      Git remote to fetch PR from (default: mine if present, else origin)
  --repo <owner/name>  GitHub repository for metadata/comments (default: inferred from remote)
  --mode <fast|ci|play> Verification mode (default: play if game dir exists, else ci)
  --game <dir>         Diablo III 2.8.0 install dir (default: $D3_GAME_DIR or ../game)
  --tlc                Also cross-check specs/tla with TLC 1.7.4 (cached with SHA-256 check)
  --no-merge           Test PR head as-is without merging onto --base
  --no-traces          Disable CHECK_TRACES=1 in play mode
  --no-timings         Disable CHECK_TIMINGS=1 in play mode
  --keep-worktree      Keep the disposable worktree after exit (for manual / real-client checks)
  --post-comment       Post the Markdown verification report to the PR via gh
  -h, --help           Show this help
EOF
}

if (( $# < 1 )); then
  usage
  exit 2
fi

if [[ "$1" == "-h" || "$1" == "--help" ]]; then
  usage
  exit 0
fi

pr=$1
shift
[[ "$pr" =~ ^[0-9]+$ ]] || { echo "Expected numeric PR number, got: $pr" >&2; exit 2; }

base="dev"
remote=""
repo=""
mode=""
game="${D3_GAME_DIR:-../game}"
run_tlc=0
do_merge=1
check_traces=1
check_timings=1
keep_worktree=0
post_comment=0
scenarios=()

while (( $# > 0 )); do
  case "$1" in
    --base) base=${2:?missing value for --base}; shift 2 ;;
    --remote) remote=${2:?missing value for --remote}; shift 2 ;;
    --repo) repo=${2:?missing value for --repo}; shift 2 ;;
    --mode) mode=${2:?missing value for --mode}; shift 2 ;;
    --game) game=${2:?missing value for --game}; shift 2 ;;
    --tlc) run_tlc=1; shift ;;
    --no-merge) do_merge=0; shift ;;
    --no-traces) check_traces=0; shift ;;
    --no-timings) check_timings=0; shift ;;
    --keep-worktree) keep_worktree=1; shift ;;
    --post-comment) post_comment=1; shift ;;
    --) shift; scenarios=("$@"); break ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Unknown option: $1" >&2; usage; exit 2 ;;
  esac
done

if [[ -z "$remote" ]]; then
  if git remote get-url mine >/dev/null 2>&1; then
    remote="mine"
  else
    remote="origin"
  fi
fi

if [[ -z "$repo" ]]; then
  remote_url=$(git remote get-url "$remote")
  if [[ "$remote_url" =~ github\.com[:/]([^/]+/[^/.]+)(\.git)?$ ]]; then
    repo="${BASH_REMATCH[1]}"
  fi
fi

game_resolved=""
if [[ -d "$game" ]]; then
  game_resolved=$(realpath "$game")
fi

if [[ -z "$mode" ]]; then
  if [[ -n "$game_resolved" && -f "$game_resolved/.build.info" ]]; then
    mode="play"
  else
    mode="ci"
  fi
fi

case "$mode" in
  fast|ci|play) ;;
  *) echo "Invalid --mode: $mode (expected fast, ci, or play)" >&2; exit 2 ;;
esac

if [[ "$mode" == "play" ]]; then
  if [[ -z "$game_resolved" || ! -f "$game_resolved/.build.info" ]]; then
    echo "Play mode requires a Diablo III install (.build.info) in --game ($game)" >&2
    exit 2
  fi
fi

if [[ -n "${TLA2TOOLS_JAR:-}" ]]; then
  run_tlc=1
fi

base_sha=$(git rev-parse --verify "${base}^{commit}")

echo "== Fetching PR #$pr from $remote"
git fetch --no-tags "$remote" "refs/pull/$pr/head" >/dev/null
pr_sha=$(git rev-parse FETCH_HEAD)

pr_title=""
pr_base=""
pr_author=""
if [[ -n "$repo" ]] && command -v gh >/dev/null 2>&1; then
  pr_meta=$(gh pr view "$pr" -R "$repo" --json title,baseRefName,author --jq '[.title, .baseRefName, .author.login] | @tsv' 2>/dev/null || true)
  if [[ -n "$pr_meta" ]]; then
    IFS=$'\t' read -r pr_title pr_base pr_author <<< "$pr_meta"
  fi
fi

tmp=$(mktemp -d "${TMPDIR:-/tmp}/d3-review-pr${pr}-XXXXXX")
wt="$tmp/worktree"

cleanup() {
  if (( keep_worktree == 0 )); then
    # git refuses to remove a worktree with submodules: deinit CascLib first, and prune what rm -rf leaves registered.
    if [[ -d "$wt" ]]; then
      git -C "$wt" submodule deinit --all --force >/dev/null 2>&1 || true
      git -C "$repo_root" worktree remove --force "$wt" >/dev/null 2>&1 || rm -rf "$wt"
    fi
    rm -rf "$tmp"
    git -C "$repo_root" worktree prune || true
  else
    echo ""
    echo "Kept review worktree at: $wt"
    echo "Cleanup when done: git -C \"$wt\" submodule deinit --all --force && git -C \"$repo_root\" worktree remove --force \"$wt\" && rm -rf \"$tmp\""
  fi
}
trap cleanup EXIT
trap 'exit 130' INT HUP
trap 'exit 143' TERM

echo "== Creating disposable worktree"
if (( do_merge == 1 )); then
  git worktree add --detach "$wt" "$base_sha" >/dev/null
else
  git worktree add --detach "$wt" "$pr_sha" >/dev/null
fi

if [[ -f "$wt/.gitmodules" ]]; then
  if [[ -e "$repo_root/external/CascLib/.git" ]]; then
    git -C "$wt" submodule update --init --reference "$repo_root/external/CascLib" >/dev/null 2>&1 || \
      git -C "$wt" submodule update --init --recursive >/dev/null
  else
    git -C "$wt" submodule update --init --recursive >/dev/null
  fi
fi

merge_status="not merged (--no-merge)"
conflicts=""
if (( do_merge == 1 )); then
  echo "== Test-merging PR #$pr (${pr_sha:0:10}) onto $base (${base_sha:0:10})"
  if git -C "$wt" -c user.name="PR Review" -c user.email="review@local" merge --no-edit "$pr_sha" >"$tmp/merge.log" 2>&1; then
    merge_status="clean merge onto \`$base\` (\`${base_sha:0:10}\`)"
  else
    merge_status="CONFLICT merging onto \`$base\` (\`${base_sha:0:10}\`)"
    conflicts=$(git -C "$wt" diff --name-only --diff-filter=U || true)
    cat <<EOF

### PR #$pr Verification Report
- **PR:** #$pr ${pr_title:+- $pr_title} ${pr_author:+(by @$pr_author)}
- **PR HEAD:** \`${pr_sha:0:10}\`
- **Merge status:** $merge_status
${pr_base:+- **GitHub base branch:** \`$pr_base\`$([[ "$pr_base" != "dev" ]] && echo " (should target \`dev\`)")}
- **Conflicting files:**
$(while IFS= read -r f; do [[ -n "$f" ]] && echo "  - \`$f\`"; done <<< "$conflicts")
EOF
    exit 1
  fi
fi

if (( do_merge == 1 )); then
  diff_shortstat=$(git -C "$wt" diff --shortstat "$base_sha" HEAD)
  changed_files=$(git -C "$wt" diff --name-only "$base_sha" HEAD)
else
  merge_base=$(git -C "$wt" merge-base "$base_sha" HEAD || true)
  if [[ -n "$merge_base" ]]; then
    diff_shortstat=$(git -C "$wt" diff --shortstat "$merge_base" HEAD)
    changed_files=$(git -C "$wt" diff --name-only "$merge_base" HEAD)
  else
    diff_shortstat="(no common ancestor with $base)"
    changed_files=""
  fi
fi

echo "== Diff summary:$diff_shortstat"

check_cmd=(tools/check.sh "$mode")
check_env=()
if [[ "$mode" == "play" ]]; then
  check_cmd+=("$game_resolved")
  if (( ${#scenarios[@]} > 0 )); then
    check_cmd+=("${scenarios[@]}")
  fi
  if (( check_traces == 1 )); then check_env+=(CHECK_TRACES=1); fi
  if (( check_timings == 1 )); then check_env+=(CHECK_TIMINGS=1); fi
fi

echo "== Running ${check_env[*]:+${check_env[*]} }${check_cmd[*]}"
check_status="PASS"
check_rc=0
if ! (cd "$wt" && env "${check_env[@]}" "${check_cmd[@]}") 2>&1 | tee "$tmp/check.log"; then
  check_status="FAIL"
  check_rc=1
fi

tlc_status="SKIPPED"
tlc_rc=0
if (( run_tlc == 1 )); then
  tla_jar="${TLA2TOOLS_JAR:-}"
  if [[ -z "$tla_jar" ]]; then
    cache_dir="${XDG_CACHE_HOME:-$HOME/.cache}/d3offline"
    mkdir -p "$cache_dir"
    tla_sha="936a262061c914694dfd669a543be24573c45d5aa0ff20a8b96b23d01e050e88"
    # 1.7.4 is a fixed release. Upstream rebuilds the 1.8.0 jar in place, which breaks a pinned digest.
    tla_jar="$cache_dir/tla2tools-1.7.4-${tla_sha:0:8}.jar"
    if [[ ! -f "$tla_jar" ]]; then
      echo "== Downloading TLC 1.7.4 to $tla_jar"
      curl -fsSL --retry 3 https://github.com/tlaplus/tlaplus/releases/download/v1.7.4/tla2tools.jar -o "$tla_jar"
    fi
    echo "$tla_sha  $tla_jar" | sha256sum -c - >/dev/null
  fi
  if [[ -x "$wt/tools/tla-check.sh" ]]; then
    echo "== Running tools/tla-check.sh --tlc-only"
    tlc_status="PASS"
    if ! (cd "$wt" && TLA2TOOLS_JAR="$tla_jar" tools/tla-check.sh --tlc-only) 2>&1 | tee "$tmp/tlc.log"; then
      tlc_status="FAIL"
      tlc_rc=1
    fi
  else
    tlc_status="SKIPPED (tools/tla-check.sh absent)"
  fi
fi

timing_warnings=""
scenario_lines=""
trace_lines=""
if [[ -f "$tmp/check.log" ]]; then
  timing_warnings=$(grep -E "held the update lock|more than Game\.UpdateFrequency" "$tmp/check.log" || true)
  if [[ "$mode" == "play" ]]; then
    scenario_lines=$(grep -E "scenario .* passed in |^ALL PASSED" "$tmp/check.log" || true)
  fi
  trace_lines=$(grep -E "^PASS (TlaCs |specs/tla|trace replay |CsCheck )|^FormalProofs ALL PASSED" "$tmp/check.log" || true)
fi

overall="PASS"
if (( check_rc != 0 || tlc_rc != 0 )); then
  overall="FAIL"
fi

{
  echo "### PR #$pr Verification Report ($overall)"
  echo ""
  echo "- **PR:** #$pr${pr_title:+ — $pr_title}${pr_author:+ (@$pr_author)}"
  echo "- **PR HEAD:** \`${pr_sha:0:10}\`"
  echo "- **Merge status:** $merge_status"
  if [[ -n "$pr_base" ]]; then
    if [[ "$pr_base" != "dev" ]]; then
      echo "- **GitHub base branch:** \`$pr_base\` (needs retarget to \`dev\`)"
    else
      echo "- **GitHub base branch:** \`$pr_base\`"
    fi
  fi
  echo "- **Diff:**${diff_shortstat:- (empty)}"
  echo "- **\`${check_env[*]:+${check_env[*]} }${check_cmd[*]}\`:** **$check_status**"
  echo "- **TLC 1.7.4 cross-check:** **$tlc_status**"

  if [[ -n "$scenario_lines" ]]; then
    echo ""
    echo "<details><summary>Play scenarios</summary>"
    echo ""
    echo '```text'
    printf '%s\n' "$scenario_lines"
    echo '```'
    echo "</details>"
  fi

  if [[ -n "$trace_lines" ]]; then
    echo ""
    echo "<details><summary>Formal verification</summary>"
    echo ""
    echo '```text'
    printf '%s\n' "$trace_lines"
    echo '```'
    echo "</details>"
  fi

  if [[ -n "$timing_warnings" ]]; then
    echo ""
    echo "**Timing warnings detected:**"
    echo '```text'
    printf '%s\n' "$timing_warnings"
    echo '```'
  fi

  if [[ -n "$changed_files" ]]; then
    file_count=$(printf '%s\n' "$changed_files" | wc -l)
    if (( file_count <= 20 )); then
      echo ""
      echo "<details><summary>Changed files ($file_count)</summary>"
      echo ""
      while IFS= read -r f; do
        [[ -n "$f" ]] && echo "- \`$f\`"
      done <<< "$changed_files"
      echo "</details>"
    fi
  fi
} > "$tmp/report.md"

echo ""
echo "================ MARKDOWN REPORT ================"
cat "$tmp/report.md"
echo "================================================="

if (( post_comment == 1 )); then
  [[ -n "$repo" ]] || { echo "Cannot post comment: unable to determine GitHub repo (pass --repo owner/name)" >&2; exit 2; }
  gh pr comment "$pr" -R "$repo" --body-file "$tmp/report.md"
  echo "Posted report to $repo#$pr"
fi

if (( check_rc != 0 || tlc_rc != 0 )); then
  exit 1
fi
