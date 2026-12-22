#!/usr/bin/env bash
# Rejects source patterns that compile and pass the regressions but break the server. Runs in about a second.
set -Eeuo pipefail
cd "${1:-$(dirname "$0")/..}"
src=src/DiIiS-NA
failed=0

reject() {
  local why=$1 hits=$2
  [[ -n "$hits" ]] || return 0
  failed=1
  echo "GUARD: $why" >&2
  while IFS= read -r hit; do echo "  $hit" >&2; done <<< "$hits"
}

search() { grep -rnP --include='*.cs' "$@" || [[ $? == 1 ]]; }

reject "Name the resource: (int)Resource.Discipline, or player.PrimaryResourceID / SecondaryResourceID. 1 is Arcanum, not 'the second resource'." \
  "$(search 'GameAttributes\.Resource_(Cur|Max_Total)\s*,\s*\d' "$src")"

reject "Powers run in every game at once, and GlobalID and TickCounter restart in each game. Keep state on the Player, Actor or PowerManager; use an array or FrozenDictionary for a constant table." \
  "$(search '\bstatic\s+[\w\s.]*\b(Dictionary|ConcurrentDictionary|HashSet|List|Queue|Stack|ConcurrentBag|ConcurrentQueue|SortedDictionary)<.*>\??\s+\w+\s*(=(?!>)|;|\{|$)' "$src/D3-GameServer/GSSystem/PowerSystem/Implementations")"

reject "CurrencyDataFull replaces every balance on the client. Call player.Inventory.UpdateCurrencies() so no currency is left out." \
  "$(search 'GenericBlobMessage\(\s*Opcodes\.CurrencyDataFull' "$src" | grep -v '/PlayerSystem/Inventory\.cs:' || true)"

exit "$failed"
