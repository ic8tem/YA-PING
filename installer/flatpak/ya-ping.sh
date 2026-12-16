#!/bin/sh
# YA-PING nel Flatpak: il programma sta in /app (sola lettura); i dati vanno in ~/.var/app/io.github.ic8tem.YA_PING/data/YA-PING
exec /app/lib/ya-ping/YA-PING "$@"
