#!/usr/bin/env bash
# Formal-model cross-check:
#   1. TlaCs self-test (C# model checker, liveness, transpiler, trace validator)
#   2. tests/FormalProofs
#   3. TLC on every specs/tla/*.tla that has a matching .cfg, when $TLA2TOOLS_JAR points at tla2tools.jar
# Usage: tools/tla-check.sh [--tlc-only] (TLC_WORKERS=N to size TLC, default auto)
set -Eeuo pipefail
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND" >&2' ERR

build() { dotnet build "$1" -c Release -warnaserror --nologo -v quiet; }

case ${1:-} in
  --tlc-only) : "${TLA2TOOLS_JAR:?Set TLA2TOOLS_JAR for TLC}" ;;
  "")
    for suite in TlaCs FormalProofs; do
      build "tests/$suite"
      args=()
      if [[ $suite == TlaCs ]]; then args=(self-test); fi
      dotnet run --project "tests/$suite" -c Release --no-build -- "${args[@]}"
    done ;;
  *) echo "usage: tools/tla-check.sh [--tlc-only]" >&2; exit 2 ;;
esac

if [[ -z "${TLA2TOOLS_JAR:-}" ]]; then
  echo "== TLC: TLA2TOOLS_JAR not set, skipped"
  exit 0
fi
if [[ ! -f "$TLA2TOOLS_JAR" ]]; then
  echo "== TLC: TLA2TOOLS_JAR=$TLA2TOOLS_JAR does not exist" >&2
  exit 2
fi
command -v java >/dev/null || { echo "== TLC: java not found" >&2; exit 2; }

jar=$(realpath "$TLA2TOOLS_JAR")
meta=$(mktemp -d)
trap 'rm -rf "$meta"' EXIT
checked=0
failed=()
shopt -s nullglob
for spec in specs/tla/*.tla; do
  name=$(basename "$spec" .tla)
  [[ -f "specs/tla/$name.cfg" ]] || { echo "Missing config for $name" >&2; exit 1; }
  echo "== TLC $name"
  checked=$((checked + 1))
  if ! (cd specs/tla && java -XX:+UseParallelGC -cp "$jar" tlc2.TLC -noGenerateSpecTE \
          -workers "${TLC_WORKERS:-auto}" -metadir "$meta/$name" -config "$name.cfg" "$name.tla"); then
    failed+=("$name")
  fi
done

echo "== TLC: $checked spec(s) checked, ${#failed[@]} failed${failed[*]:+: ${failed[*]}}"
if ((checked == 0 || ${#failed[@]})); then exit 1; fi
