#!/bin/sh
# YA-PING - installazione per Mac nella cartella personale ~/YA-PING (YA-PING.app e cartella data insieme)
SRC="$(cd "$(dirname "$0")" && pwd)"
DEST="$HOME/YA-PING"
echo "Installo YA-PING in $DEST"
mkdir -p "$DEST"
rm -rf "$DEST/YA-PING.app"
cp -R "$SRC/YA-PING.app" "$DEST/"
[ -f "$SRC/LEGGIMI.txt" ] && cp "$SRC/LEGGIMI.txt" "$DEST/"
# il programma non e' firmato da Apple: tolgo il blocco di "scaricato da Internet"
xattr -dr com.apple.quarantine "$DEST/YA-PING.app" 2>/dev/null || true
echo "Fatto. Apro YA-PING..."
open "$DEST/YA-PING.app"
