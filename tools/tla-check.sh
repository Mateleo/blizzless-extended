#!/usr/bin/env bash
# Formal-model cross-check:
#   1. TlaCs self-test (C# model checker, liveness, transpiler, trace validator)
#   2. tests/FormalProofs, when that project exists
#   3. TLC on every specs/tla/*.tla that has a matching .cfg, when $TLA2TOOLS_JAR points at tla2tools.jar
# Usage: tools/tla-check.sh   (TLC_WORKERS=N to size TLC, default auto)
set -Eeuo pipefail
cd "$(dirname "$0")/.."
export PATH="$PATH:$HOME/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND" >&2' ERR

build() { dotnet build "$1" -c Release -warnaserror --nologo -v quiet; }

echo "== TlaCs self-test"
build tests/TlaCs
dotnet run --project tests/TlaCs -c Release --no-build -- self-test

if compgen -G "tests/FormalProofs/*.csproj" >/dev/null; then
  echo "== FormalProofs"
  build tests/FormalProofs
  dotnet run --project tests/FormalProofs -c Release --no-build
else
  echo "== FormalProofs: not present, skipped"
fi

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
  [[ -f "specs/tla/$name.cfg" ]] || continue
  echo "== TLC $name"
  checked=$((checked + 1))
  if ! (cd specs/tla && java -XX:+UseParallelGC -cp "$jar" tlc2.TLC -deadlock -noGenerateSpecTE \
          -workers "${TLC_WORKERS:-auto}" -metadir "$meta/$name" -config "$name.cfg" "$name.tla"); then
    failed+=("$name")
  fi
done

echo "== TLC: $checked spec(s) checked, ${#failed[@]} failed${failed[*]:+: ${failed[*]}}"
if ((${#failed[@]})); then exit 1; fi
