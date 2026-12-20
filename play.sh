#!/usr/bin/env bash
# Linux launcher: points Diablo III (running under Wine or Proton) at the local server, starts the game, and
# switches back to Blizzard's servers when the game closes. The server's certificate is trusted once and
# left in place; only the hosts redirect is toggled. "./play.sh --undo" removes both.
#
# Settings, from the environment or the .env file next to this script:
#   D3_GAME_DIR  Diablo III folder (the one with .build.info), e.g. ~/Games/battlenet/drive_c/Program Files (x86)/Diablo III
#   D3_RUN       command that runs a Windows program in the game's prefix (default: wine). Examples:
#                D3_RUN="umu-run"   with WINEPREFIX and PROTONPATH set, or  D3_RUN="lutris-wine"
#   WINEPREFIX   the prefix Battle.net installed the game into
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
[ -f "$here/.env" ] && set -a && . "$here/.env" && set +a

marker='# D3Offline'
hosts='us.actual.battle.net eu.actual.battle.net telemetry-in.battle.net iir.blizzard.com'
anchor=d3offline-local-ca

die() { echo "play.sh: $*" >&2; exit 1; }

set_redirect() {
  local tmp; tmp="$(mktemp)"
  grep -v -- "$marker\$" /etc/hosts > "$tmp" || true
  if [ "$1" = on ]; then for h in $hosts; do echo "127.0.0.1 $h $marker"; done >> "$tmp"; fi
  sudo tee /etc/hosts < "$tmp" >/dev/null
  rm -f "$tmp"
}

# The server writes a DER certificate; system stores want PEM. Wine reads the system store.
install_ca() {
  local pem; pem="$(mktemp)"
  openssl x509 -inform DER -in "$1" -out "$pem" 2>/dev/null || cp "$1" "$pem"
  if command -v update-ca-certificates >/dev/null; then   # Debian, Ubuntu, openSUSE
    sudo install -m 644 "$pem" "/usr/local/share/ca-certificates/$anchor.crt" && sudo update-ca-certificates >/dev/null
  elif command -v trust >/dev/null; then                  # Arch, Fedora
    sudo install -m 644 "$pem" "/etc/ca-certificates/trust-source/anchors/$anchor.crt" 2>/dev/null ||
      sudo install -m 644 "$pem" "/etc/pki/ca-trust/source/anchors/$anchor.crt"
    sudo trust extract-compat 2>/dev/null || sudo update-ca-trust
  else
    die "don't know how to add a certificate on this system; trust $1 by hand"
  fi
  rm -f "$pem"
}

untrust() {
  sudo rm -f "/usr/local/share/ca-certificates/$anchor.crt" "/etc/ca-certificates/trust-source/anchors/$anchor.crt" \
    "/etc/pki/ca-trust/source/anchors/$anchor.crt"
  if command -v update-ca-certificates >/dev/null; then sudo update-ca-certificates --fresh >/dev/null
  elif command -v trust >/dev/null; then sudo trust extract-compat 2>/dev/null || sudo update-ca-trust; fi
}

if [ "${1:-}" = --undo ]; then
  set_redirect off
  untrust
  echo "Removed the redirect and the D3Offline certificate."
  exit 0
fi

[ -n "${D3_GAME_DIR:-}" ] || die "set D3_GAME_DIR to your Diablo III folder (in the environment or in .env)"
exe="$D3_GAME_DIR/x64/Diablo III64.exe"
[ -f "$exe" ] || die "no $exe"

# Native server, or the Docker one (docker-compose.yml keeps its certificate in data/cert).
ca=""
for c in "${XDG_DATA_HOME:-$HOME/.local/share}/D3Offline/D3Offline-LocalCA.cer" "$here/data/cert/D3Offline-LocalCA.cer"; do
  [ -f "$c" ] && ca="$c" && break
done
[ -n "$ca" ] || die "no server certificate yet; start the server once so it can generate one"
(exec 3<>/dev/tcp/127.0.0.1/1119) 2>/dev/null || die "the server is not running on port 1119; start it first"

fingerprint() { openssl x509 -inform DER -in "$1" -noout -fingerprint -sha256 2>/dev/null || openssl x509 -in "$1" -noout -fingerprint -sha256; }
installed=""
for f in /usr/local/share/ca-certificates /etc/ca-certificates/trust-source/anchors /etc/pki/ca-trust/source/anchors; do
  [ -f "$f/$anchor.crt" ] && installed="$f/$anchor.crt"
done
if [ -z "$installed" ] || [ "$(fingerprint "$ca")" != "$(openssl x509 -in "$installed" -noout -fingerprint -sha256)" ]; then
  echo "Trusting this server's certificate (one time, needs sudo)."
  install_ca "$ca"
fi

set_redirect on
trap 'set_redirect off; echo "Game closed. Diablo III uses Blizzard'"'"'s servers again."' EXIT
echo "Diablo III is pointed at the local server. Close the game to switch back."
cd "$D3_GAME_DIR/x64"
${D3_RUN:-wine} "Diablo III64.exe" -launch
