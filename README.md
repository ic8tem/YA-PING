# YA-PING

![YA-PING, Vista MSHV](docs/ya-ping/foto/vista-mshv-1024x768.png)

Programma per il **meteor scatter** dei radioamatori, 28-432 MHz: decodifica **MSK144, FSK441, JTMS, ISCAT, JT6M**.
All'avvio la **Vista MSHV**; con la pillola **«YA-MS»** in alto (o F2) la stessa finestra mostra la grafica completa di **YA-MS**
(previsioni degli sciami, HOT A/B, lato consigliato, radiante, radar), mentre la ricezione continua.
A cura di Costantino Cerrotta **IC8TEM**. Licenza **GNU GPL v3 o successiva** (LICENSE, crediti in NOTICE.md).

Gira su Windows 10/11 e Windows 7 SP1 (4 GB, 2 core), Linux x86_64 e ARM (Raspberry Pi), Alpine, macOS.

## Da dove viene
- tutto **YA-MS 1.8.35** (calcoli e grafica completa, dietro la pillola «YA-MS»);
- la parte MSK144, FSK441, JT6M, JTMS, ISCAT di **NBMODES-IC8TEM**: decoder di MSHV (LZ2HV) portati in C#, ZAP e NB2;
- all'avvio la **Vista MSHV** di NBMODES 1.10.0 (bozzetti approvati in docs/ya-ping).

## Versione 0.4
HOT A e HOT B del corrispondente con un clic verso YA-ROT o PstRotator; previsioni con le 24 ore di ogni sciame, leggibili a 1024x768.
Ricezione: audio dalla radio, display meteor scatter, decodifica a fine periodo (15/30 s), in tempo reale per MSK144, o col clic su un ping, file WAV, previsioni di YA-MS.
Trasmissione nei cinque modi con i generatori di MSHV: PTT con VOX, RTS/DTR o CAT (Hamlib rigctld), macro Tx come MSHV, Auto Seq (nei modi a testo libero con una piccola rete neurale che riconosce i messaggi rovinati), watchdog, log ADIF.
La trasmissione non parte mai da sola: serve «Abilita TX» premuto dall'operatore.

## Scaricare
Pagina [Releases](https://github.com/ic8tem/YA-PING/releases): installatori e archivi per ogni sistema.

## Compilare
Serve il .NET SDK 10 (8 per `-p:Net8=true`, 6 per Windows 7 con `-p:Windows7=true`).

```bash
dotnet build -c Release
```

```bash
dotnet publish -c Release -r linux-x64 --self-contained -o publish/linux-x64
```

Prova dei decoder contro le uscite di MSHV (tests/attesi):

```bash
bash tests/prova_decoder.sh publish/linux-x64/YA-PING
```
