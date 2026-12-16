# YA-PING: piano a tappe (13/12/2026)

Programma solo meteor scatter di IC8TEM. Modi MSK144, FSK441, JTMS, ISCAT, JT6M; bande 28, 40, 50, 70, 144, 222, 432 MHz.
Grafica: `YA-PING-bozzetti-approvati-13dic.html`, da applicare **alla lettera**. Inizio del codice: mercoledì 16/12/2026 («da mercoledì scrivi il codice», IC8TEM, 13/12), dalla tappa 1.

## Regole ferme
- BORDI SOTTILI (IC8TEM, 13/12: «vorrei bordi meno spessi»): mai più di 1 pixel e tenui fra le zone; pulsanti pieni senza contorno;
  margini laterali 8 pixel; riga delle fasi del QSO 1 pixel. In Qt: niente QGroupBox né QFrame in rilievo, divisori larghi 1 pixel con presa più larga.
- GRAFICA UNICA simile a MSHV (IC8TEM, 13/12: «abbiamo detto grafica unica simile a MSHV»): una sola disposizione, la A. Niente viste da scegliere
  (normale, JTDX, compatta...) come in NBMODES. Su schermi piccoli è la stessa A che si stringe, con i pezzi nello stesso ordine.
- Licenza GPLv3 (base NBMODES, WSJT-X, MSHV). I calcoli di YA-MS 1.8.34 entrano con il permesso dell'autore, scritto nell'intestazione dei file.
- Secondo eseguibile nello stesso progetto di NBMODES: le librerie sono comuni, la finestra principale è nuova.
  `mainwindow.cpp` e `mainwindow_nbmlayout.cpp` (40.215 righe insieme) NON si copiano.
- Windows 7, 4 GB, 2 core: i calcoli di previsione stanno in un thread a bassa priorità e mai durante la decodifica.
- La trasmissione non parte mai da sola. Il rotore chiede conferma e non gira in trasmissione.
- NBMODES non deve cambiare comportamento: le sue prove passano prima e dopo ogni tappa.

## Che cosa si riusa (controllato: nessuno di questi file include la finestra principale)
Display dei ping, motore MSHV, sequenza FSK441, riconoscitore MS, statistica dei ping, rotore, chat KST, «Rientro CQ», CALL3,
dati di LIVETROPOVHF, PSK Reporter, log, temi: `widgets/Nbm{PingDisplay,MshvEngine,Fsk441Seq,Fsk441NRunner,MsPriori,PingStats,
Rotator,KstChat,KstDialog,CqReturn,Call3,LiveTropo,PskMap,PskHeard,LogBook,Theme}`. CAT e audio: `wsjt_qt`, `wsjt_qtmm`. Decoder: `mshvms`, `wsjt_fort`.

Da chiarire nella tappa 1: il decoder MSK144 in tempo reale (`mskrtd`) è chiamato dentro `hspec`, in Fortran, con stato condiviso
con la finestra principale. Va isolato, oppure in YA-PING si usa il solo decoder MSHV.

## Tappe
| N | Lavoro | Finita quando |
|---|---|---|
| 0 | HOT unico con lato geografico (va con la voce 403, in NBMODES) | Riga di decodifica, etichetta e rotore danno lo stesso azimut |
| 1 | Finestra A con i soli decoder: audio in ingresso, display dei ping, decodifiche. Niente CAT, niente trasmissione | Un WAV di prova dà le stesse decodifiche di NBMODES; la foto coincide con il bozzetto A |
| 2 | CAT, messaggi, sequenza, trasmissione, Log | Provata con radio finta; poi prova in aria fatta da IC8TEM |
| 3 | Calcoli di YA-MS in C++, finestra Tratta, fascia delle 24 ore | Venti tratte uguali ai numeri di YA-MS; tempi misurati con 2 core |
| 4 | Orizzonte: profilo dal terreno o a mano, azimut consigliato | Con orizzonte piatto il risultato è quello della tappa 3 |
| 5 | Sked e KST con HOT e resa | Uno sked scritto in chat arriva nell'agenda con un clic |
| 6 | Ionizzazione, strato atteso (senza rete) | Mappa ogni minuto senza rallentare la decodifica |
| 7 | Ionizzazione, strato confermato: collegamenti MS in rete e radar di Collm | Senza rete resta lo strato atteso, con l'età dei dati scritta |
| 8 | La A su schermi piccoli (1024×600), temi, manuale, installatore, sito | Provato su Windows 7 |

Le tappe 1 e 2 danno già un programma utilizzabile. Dalla 3 in poi ognuna è utile da sola.

## Decisioni aperte (IC8TEM)
1. Frequenze di serie: dal foglio dato da IC8TEM, «European suggested frequencies for weak signal digital modes», 3ª versione, 20/3/2025:

   | MHz | MSK144 | FSK441 | JT6M |
   |---|---|---|---|
   | 50 | 50.280 (15 s) | 50.270 (15 s, nel foglio con «?») | 50.230 |
   | 70 | 70.174, Italia 70.210 | a scelta | a scelta |
   | 144 | 144.360 (30 s) | 144.370 | a scelta |
   | 432 | a scelta (NBMODES ha 432.360) | 432.370 | non usuale |

   Nel foglio non ci sono JTMS, ISCAT e le bande 28, 40 e 222: restano vuote e le scrive l'utente.
   Differenze con NBMODES (`models/FrequencyList.cpp`, MSK144 Regione 1): 50.380 invece di 50.280, 70.230 invece di 70.174/70.210.
   DECISO (13/12, «Sì, quelle del foglio»): in YA-PING vale il foglio. NBMODES non si tocca.
2. DECISO (13/12, «sì»): trasmissione spenta di serie su 40, 70 e 222 MHz, la accende l’utente.
3. FSK315, che NBMODES ha già: fuori, come da elenco dei modi, salvo richiesta.
4. Nome YA-PING: controllare che non sia già usato prima di pubblicare.
5. Dati del radar di Collm: verificare le condizioni d'uso dell'ente prima della tappa 7.
