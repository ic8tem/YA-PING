#!/usr/bin/env bash
# YA-PING - AppImage (un solo file, gira su quasi tutte le distribuzioni Linux con glibc).
# L'AppImage e' in sola lettura: al primo avvio (e a ogni nuova versione) copia il programma in ~/YA-PING
# e lo avvia da li', cosi' la cartella data resta accanto al programma, come negli altri pacchetti.
# Uso: installer/make-appimage.sh <rid> <versione> <cartella pubblicata> <cartella di uscita>
set -euo pipefail
RID="$1"; VERSION="$2"; SRC="$3"; OUT="$4"
case "$RID" in
  linux-x64)   ARCH=x86_64 ;;
  linux-arm64) ARCH=aarch64 ;;
  *) echo "rid non gestito: $RID"; exit 1 ;;
esac
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
A="$(mktemp -d)/YA-PING.AppDir"
mkdir -p "$A/opt/ya-ping" "$A/usr/share/icons/hicolor/256x256/apps"
cp -R "$SRC/." "$A/opt/ya-ping/"
chmod 755 "$A/opt/ya-ping/YA-PING"
echo "$VERSION" > "$A/opt/ya-ping/VERSIONE_PACCHETTO"
cp "$ROOT/src/Assets/ya-ping-256.png" "$A/ya-ping.png"
cp "$ROOT/src/Assets/ya-ping-256.png" "$A/usr/share/icons/hicolor/256x256/apps/ya-ping.png"
cat > "$A/ya-ping.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=YA-PING
Comment=Meteor scatter MSK144 FSK441 JTMS ISCAT JT6M
Exec=AppRun
Icon=ya-ping
Terminal=false
Categories=HamRadio;Science;Utility;
EOF
cat > "$A/AppRun" <<'EOF'
#!/bin/sh
# YA-PING: copia il programma in ~/YA-PING (solo la prima volta o con una versione nuova) e lo avvia.
HERE="$(dirname "$(readlink -f "$0")")"
DEST="$HOME/YA-PING"
NEW="$(cat "$HERE/opt/ya-ping/VERSIONE_PACCHETTO" 2>/dev/null)"
OLD="$(cat "$DEST/VERSIONE_PACCHETTO" 2>/dev/null)"
if [ ! -x "$DEST/YA-PING" ] || [ "$NEW" != "$OLD" ]; then
  mkdir -p "$DEST"
  cp -R "$HERE/opt/ya-ping/." "$DEST/"
  chmod +x "$DEST/YA-PING"
fi
cd "$DEST" && exec "$DEST/YA-PING" "$@"
EOF
chmod 755 "$A/AppRun"
T="$(mktemp -d)"
curl -fsSL -o "$T/appimagetool" "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$(uname -m).AppImage"
chmod +x "$T/appimagetool"
mkdir -p "$OUT"
ARCH=$ARCH "$T/appimagetool" --appimage-extract-and-run "$A" "$OUT/YA-PING-${VERSION}-${ARCH}.AppImage"
ls -la "$OUT/YA-PING-${VERSION}-${ARCH}.AppImage"
