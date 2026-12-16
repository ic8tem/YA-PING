# YA-PING: passaggio di consegne (16/12/2026)

Esportato dalla sessione locale «YA-PING: nuovo programma meteor scatter». Finora **nessuna riga di codice e nessuna compilazione**: ci sono solo decisioni, piano e bozzetti approvati da IC8TEM.

## Che cosa c'è in questa cartella
| File | Che cos'è |
|---|---|
| `YA-PING-piano.md` | Piano a tappe 0–8, regole ferme, moduli di NBMODES da riusare, frequenze, decisioni. **Da leggere per primo.** |
| `YA-PING-bozzetti-approvati-13dic.html` | Bozzetti approvati: è il riferimento da applicare **alla lettera**. Si apre nel browser. |
| `YA-PING-bozzetti.html` | Copia di lavoro, identica a quella approvata. |
| `decisioni-ic8tem.md` | Le decisioni di IC8TEM con le sue parole, in breve. |
| `yams-hot-ab-per-voce-403.md` | Confronto HOT A/B fra YA-MS e NBMODES (`lib/azdist.f90`), utile per la tappa 0. |
| `bozzetti-programma-ms.html` | Primi tre bozzetti A/B/C. Solo storia: la B e la C sono superate. |
| `foto/*.png` | Foto 1366×790 di ogni vista dei bozzetti approvati. |

Viste dei bozzetti, da aggiungere in fondo all'indirizzo: `#tratta`, `#orizzonte`, `#ionizzazione`, `#sked`, `#kst`, `#log`, `#opzioni/<pagina>`, `#tx`, `#fsk`; `?chiaro` per il tema chiaro.

## Il programma in una riga
YA-PING: programma nuovo, solo meteor scatter, GPLv3. Base NBMODES (`github.com/ic8tem/NBMODES-IC8TEM`), calcoli da YA-MS 1.8.34 (`github.com/ic8tem/YA-MS`), che l'autore IC8TEM concede in GPLv3. Modi: MSK144, FSK441, JTMS, ISCAT, JT6M. Bande: 28, 40, 50, 70, 144, 222 e 432 MHz.

## Decisioni ferme (tutte del 13/12)
- Grafica unica simile a MSHV: solo la finestra A, niente viste da scegliere.
- Bordi sottili: al massimo 1 pixel, pulsanti senza contorno, margini 8 pixel.
- Frequenze del foglio europeo V3 (20/3/2025), non quelle di NBMODES: MSK144 50.280 e 70.174 (Italia 70.210).
- Trasmissione spenta di serie su 40, 70 e 222 MHz.
- Orizzonte dal terreno Copernicus di LIVETROPOVHF, oppure disegnato a mano.
- Finestre Orizzonte e Ionizzazione presunta approvate.

## Regole di lavoro di IC8TEM
- Parlare e scrivere solo in italiano, breve.
- Mai `git push` senza il suo via esplicito, ogni volta.
- Mai trasmettere, PTT, Tune; mai muovere un rotore vero.
- Niente Python: script in node o PowerShell.
- Niente API di Windows 8 o successive: deve girare su Windows 7, 4 GB, 2 core.
- Compilazione al massimo `-j 3`.
- I numeri delle voci di NBMODES li assegna solo la sessione generale.

## Attenzione per una sessione in cloud
- La sessione in cloud **non vede i file di questo PC**. Questa cartella va caricata nel repository (per esempio in `docs/ya-ping/` di un ramo nuovo) oppure allegata.
- NBMODES si compila con MSYS2 ucrt64 su Windows. In cloud (Linux) il codice si può scrivere e, in parte, compilare, ma la prova su Windows 7 e quella con un WAV contro NBMODES vanno fatte sul PC di IC8TEM.
- La tappa 0 (HOT A/B) tocca NBMODES e va con la voce 403: coordinarsi con la sessione generale prima di toccarla.

## Testo pronto per la sessione in cloud
> Lavori su YA-PING, nuovo programma solo meteor scatter di IC8TEM. Leggi prima `LEGGIMI-PASSAGGIO.md`, `YA-PING-piano.md` e `decisioni-ic8tem.md` nella cartella `docs/ya-ping/`, poi apri `YA-PING-bozzetti-approvati-13dic.html`. Comincia dalla tappa 1: finestra A, solo ricezione e decodifica, niente CAT e niente trasmissione, bozzetto A alla lettera e bordi sottili. Lavora in un ramo tuo, mai push senza il via di IC8TEM, niente Python, niente API oltre Windows 7. Parla in italiano, breve.
