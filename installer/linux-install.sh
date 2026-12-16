#!/bin/sh
# YA-PING - installazione per Linux nella cartella personale ~/YA-PING (programma e cartella data insieme)
set -e
SRC="$(cd "$(dirname "$0")" && pwd)"
DEST="$HOME/YA-PING"
echo "Installo YA-PING in $DEST"
mkdir -p "$DEST"
# copia tutto; i file creati dal programma (config.ini, archivi, mappa) restano
cp -R "$SRC/." "$DEST/"
rm -f "$DEST/installa.sh"
chmod +x "$DEST/YA-PING"
mkdir -p "$HOME/.local/share/applications" "$HOME/.local/share/icons/hicolor/256x256/apps"
cp "$DEST/ya-ping.png" "$HOME/.local/share/icons/hicolor/256x256/apps/ya-ping.png"
cat > "$HOME/.local/share/applications/ya-ping.desktop" <<DESK
[Desktop Entry]
Type=Application
Name=YA-PING
Comment=Meteor scatter MSK144 FSK441 JTMS ISCAT JT6M
Exec="$DEST/YA-PING"
Path=$DEST
Icon=ya-ping
Terminal=false
Categories=HamRadio;Science;Utility;
DESK
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$HOME/.local/share/applications" || true
echo "Fatto. Avvia YA-PING dal menu delle applicazioni oppure con: $DEST/YA-PING"
