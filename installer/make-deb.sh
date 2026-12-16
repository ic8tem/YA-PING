#!/usr/bin/env bash
# YA-PING - pacchetto .deb (Debian, Ubuntu, Mint, Raspberry Pi OS).
# Il pacchetto mette il programma in /opt/ya-ping; al primo avvio (e a ogni nuova versione) il lanciatore
# /usr/bin/ya-ping lo copia nella cartella personale ~/YA-PING e lo avvia da li': cosi' la cartella data resta
# accanto al programma, scrivibile dall'utente, e non si scrive nulla altrove.
# Uso: installer/make-deb.sh <rid> <versione> <cartella pubblicata> <cartella di uscita>
set -euo pipefail
RID="$1"; VERSION="$2"; SRC="$3"; OUT="$4"
case "$RID" in
  linux-x64)   ARCH=amd64 ;;
  linux-arm64) ARCH=arm64 ;;
  linux-arm)   ARCH=armhf ;;
  *) echo "rid non gestito: $RID"; exit 1 ;;
esac
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PKG="$(mktemp -d)/ya-ping_${VERSION}_${ARCH}"

install -d "$PKG/DEBIAN" "$PKG/opt/ya-ping" "$PKG/usr/bin" "$PKG/usr/share/applications" \
           "$PKG/usr/share/icons/hicolor/256x256/apps" "$PKG/usr/share/doc/ya-ping"
cp -R "$SRC/." "$PKG/opt/ya-ping/"
chmod 755 "$PKG/opt/ya-ping/YA-PING"
echo "$VERSION" > "$PKG/opt/ya-ping/VERSIONE_PACCHETTO"
install -m 644 "$ROOT/src/Assets/ya-ping-256.png" "$PKG/usr/share/icons/hicolor/256x256/apps/ya-ping.png"
install -m 644 "$ROOT/README.md" "$PKG/usr/share/doc/ya-ping/README.md"
cat "$ROOT/NOTICE.md" "$ROOT/LICENSE" > "$PKG/usr/share/doc/ya-ping/copyright"
chmod 644 "$PKG/usr/share/doc/ya-ping/copyright"

cat > "$PKG/usr/bin/ya-ping" <<'EOF'
#!/bin/sh
# YA-PING: copia il programma in ~/YA-PING (solo la prima volta o con una versione nuova) e lo avvia.
# I file creati dal programma (data/config.ini, archivi, mappa) non vengono toccati.
DEST="$HOME/YA-PING"
NEW="$(cat /opt/ya-ping/VERSIONE_PACCHETTO 2>/dev/null)"
OLD="$(cat "$DEST/VERSIONE_PACCHETTO" 2>/dev/null)"
if [ ! -x "$DEST/YA-PING" ] || [ "$NEW" != "$OLD" ]; then
  mkdir -p "$DEST"
  cp -R /opt/ya-ping/. "$DEST/"
  chmod +x "$DEST/YA-PING"
fi
cd "$DEST" && exec "$DEST/YA-PING" "$@"
EOF
chmod 755 "$PKG/usr/bin/ya-ping"

cat > "$PKG/usr/share/applications/ya-ping.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=YA-PING
Comment=Efficienza degli sciami meteorici per il meteor scatter
Exec=/usr/bin/ya-ping
Icon=ya-ping
Terminal=false
Categories=HamRadio;Science;Utility;
EOF

SIZE=$(du -sk "$PKG" | cut -f1)
cat > "$PKG/DEBIAN/control" <<EOF
Package: ya-ping
Version: ${VERSION}
Section: hamradio
Priority: optional
Architecture: ${ARCH}
Installed-Size: ${SIZE}
Depends: libfontconfig1, libx11-6, libice6, libsm6
Maintainer: Costantino Cerrotta IC8TEM <ic8tem@users.noreply.github.com>
Homepage: https://github.com/ic8tem/YA-PING
Description: meteor scatter MSK144 FSK441 JTMS ISCAT JT6M
 Meteor scatter: decodifica MSK144, FSK441, JTMS, ISCAT e JT6M con le previsioni di YA-MS
 per i collegamenti radioamatoriali in meteor scatter (50-432 MHz).
 Al primo avvio il programma si copia in ~/YA-PING con la sua cartella data.
EOF

cat > "$PKG/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database -q || true
command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q /usr/share/icons/hicolor || true
exit 0
EOF
chmod 755 "$PKG/DEBIAN/postinst"

mkdir -p "$OUT"
dpkg-deb --root-owner-group --build "$PKG" "$OUT/ya-ping_${VERSION}_${ARCH}.deb"
dpkg-deb --info "$OUT/ya-ping_${VERSION}_${ARCH}.deb" | head -12 || true
