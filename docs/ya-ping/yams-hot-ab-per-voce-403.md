# HOT A/B: NBMODES e YA-MS a confronto (letto il 13/12, YA-MS 1.8.34; utile alla voce 403)

Solo lettura del codice, nessuna prova numerica eseguita.

- YA-MS (`src/Core/MsModel.cs`, `ComputeHot`, `AmsOffsetDeg`): A = sempre a SINISTRA della mia tratta, B = a destra.
  Scarto dalla tabella AMS: 13° fino a 1000 km, 11° a 1250, 10° da 1500 in su. Distanza dal punto medio = (D/2)·tan(scarto);
  in alternativa una distanza scritta a mano, 150 km di partenza.
- NBMODES, riga di decodifica (`widgets/mainwindow.cpp:4468-4486`): stessa regola e stessa tabella di YA-MS.
- NBMODES, `lib/azdist.f90:59-105` (etichetta azimut «A:»/«B:»): A = az - daz se sono io la stazione più a est, altrimenti
  A = az + daz. Cioè A è lo stesso punto geografico per le due stazioni. Verso un DX più a est di me, A e B sono quindi
  SCAMBIATI rispetto alla riga di decodifica e a YA-MS.
- Scarti: uguali o quasi da 1000 km in su. Sotto, azdist allarga (14° a 900 km, 15° a 800, 16° a 700, 18° a 600, 21° a 500),
  YA-MS resta a 13°.
- `azdist`: sotto 500 km `u` non viene assegnata e, per il `save`, resta quella della tratta calcolata prima: `daz` può cambiare
  secondo la tratta precedente.
- Migliore fra A e B: azdist usa solo l'ora locale e l'orientamento della tratta (regola per le sporadiche); YA-MS somma
  ZHR × efficienza × lato per ogni sciame attivo (`src/UI/MainWindow.cs:1528-1543`), ogni minuto.
- Attenzione per lo sked: con la regola di YA-MS le due stazioni, se puntano tutte e due «A», guardano punti opposti.
