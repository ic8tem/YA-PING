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

## Versione 0.2 (tappa 1)
Sola ricezione: audio dalla radio, display meteor scatter, decodifica a fine periodo (15/30 s) o col clic su un ping, file WAV, previsioni di YA-MS.
Non trasmette: la trasmissione non parte mai da sola, e CAT/PTT/sequenza arrivano con la tappa 2.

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
