#!/usr/bin/env bash
# YA-PING - pacchetto Slackware (.txz), ricavato dal .deb dello stesso rid: stessi file del .deb
# (/opt/ya-ping, lanciatore /usr/bin/ya-ping che al primo avvio copia il programma in ~/YA-PING).
# Si installa da root con: installpkg ya-ping-<versione>-<arch>-1_ic8tem.txz
# Uso: installer/make-txz.sh <rid> <versione> <file .deb> <cartella di uscita>
set -euo pipefail
RID="$1"; VERSION="$2"; DEB="$3"; OUT="$4"
case "$RID" in
  linux-x64)   ARCH=x86_64 ;;
  linux-arm64) ARCH=aarch64 ;;
  linux-arm)   ARCH=arm ;;
  *) echo "rid non gestito: $RID"; exit 1 ;;
esac
T="$(mktemp -d)"
dpkg-deb -x "$DEB" "$T"
mkdir -p "$T/install"
# slack-desc: 11 righe che iniziano con il nome del pacchetto
cat > "$T/install/slack-desc" <<'EOF'
     |-----handy-ruler------------------------------------------------------|
ya-ping: ya-ping (meteor scatter MSK144 FSK441 JTMS ISCAT JT6M)
ya-ping:
ya-ping: Meteor scatter: decodifica MSK144, FSK441, JTMS, ISCAT e JT6M con le previsioni di YA-MS
ya-ping: per i collegamenti radioamatoriali in meteor scatter (50-432 MHz).
ya-ping: Al primo avvio il programma si copia in ~/YA-PING con la sua cartella
ya-ping: data. A cura di Costantino Cerrotta IC8TEM.
ya-ping:
ya-ping: https://github.com/ic8tem/YA-PING
ya-ping:
ya-ping:
ya-ping:
EOF
cat > "$T/install/doinst.sh" <<'EOF'
if [ -x /usr/bin/update-desktop-database ]; then /usr/bin/update-desktop-database -q usr/share/applications >/dev/null 2>&1; fi
if [ -x /usr/bin/gtk-update-icon-cache ]; then /usr/bin/gtk-update-icon-cache -q usr/share/icons/hicolor >/dev/null 2>&1; fi
EOF
SV="${VERSION//-/_}"
mkdir -p "$OUT"
tar -C "$T" --owner=0 --group=0 -cJf "$OUT/ya-ping-${SV}-${ARCH}-1_ic8tem.txz" install opt usr
ls -la "$OUT/ya-ping-${SV}-${ARCH}-1_ic8tem.txz"
