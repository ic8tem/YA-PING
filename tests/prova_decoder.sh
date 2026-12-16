#!/usr/bin/env bash
# YA-PING - prova dei decoder: le righe di YA-PING devono essere uguali a quelle del decoder originale di MSHV (LZ2HV, copia di
# NBMODES-IC8TEM) sugli stessi WAV. I file tests/attesi/*.txt sono stati scritti con tools/mshv_ms/ms_ndecode di NBMODES.
# Uso: bash tests/prova_decoder.sh <eseguibile di YA-PING>
set -u
EXE="${1:-./YA-PING}"; case "$EXE" in /*) ;; *) EXE="$PWD/$EXE" ;; esac
cd "$(dirname "$0")"
fail=0
for f in attesi/*.txt; do
  n=$(basename "$f" .txt)            # es. MSK144, FSK441, JTMS, ISCAT-A, ISCAT-B, JT6M
  wavs=$(sed -n 's/\t#$//p' "$f" | tr '\n' ' ')
  out=$(cd wav && "$EXE" --decodifica "$n" $wavs 2>&1)
  if diff -u "$f" <(echo "$out") > "/tmp/diff_$n.txt"; then echo "OK   $n"; else echo "DIFF $n"; cat "/tmp/diff_$n.txt"; fail=1; fi
done
exit $fail
