# Proposte per i modi MS di YA-PING (MSK144, FSK441, JTMS, ISCAT A/B, JT6M)

Ricerca del 15/12/2026. Riferimento: copia NBMODES `/home/user/ic8tem/nbmodes-ic8tem/mshv/` (MSHV 2.76.7 + modifiche IC8TEM).
Sorgenti scaricati in `/tmp/claude-0/s/326662963403/scratchpad/research/` (`mshv2766/`, `mshv2767/`, `wsjtx301/`, `impr/`, `gh/`).

## Sintesi

- **MSHV**: l'ultima versione pubblicata su SourceForge è la **2.76.7** (5/10/2026), la stessa da cui parte NBMODES. Su GitHub c'è il repository ufficiale **LZ2HV/MSHV** con la **2.76.8 rc030** (commit `fdef9f8`, 11/12/2026). Per i cinque modi la 2.76.8 cambia quasi solo cose di Qt5/Qt6 (`count()`→`size()`, `midRef`→`mid`, `QRegExp`→`QRegularExpression`, `#define I _Complex_I`). L'unica modifica di sostanza è l'inizializzazione di `indices[0]` in `detectmsk144`. FSK441, JTMS, ISCAT e JT6M sono identici in 2.76.6, 2.76.7 e 2.76.8rc. Fra la 2.76.6 e la 2.76.7 sono cambiati solo il reset dell'AP7 FT8/FT4/FT2 al cambio di banda e qualche riformattazione.
- **La copia NBMODES è più avanti di MSHV** per MSK144 e FSK441: blanker LPC, NB a impulsi e limitatore, ZAP delle portanti, colonna Width, interruttore delle trame singole (voce 9e), somma dei ping FSK441 (voce 150). È più avanti anche di `ic8tem/MSHV-IC8TEM` su GitHub, che non ha il limitatore della voce 370 né le voci 9e e 150.
- **WSJT-X**: i file MSK della 3.0.1 (SourceForge) sono identici al ramo 2.7 (2024). Le novità stanno solo nel ramo **`release/3.3`** di **github.com/WSJTX/wsjtx** (3.3.0-beta13, 8/12/2026), e sono correzioni di robustezza e bug, **nessun guadagno di sensibilità**.
- **WSJT-X Improved / «WS» 3.2.0** (DG2YCB): rispetto alla 3.0.1 cambiano solo `msk144spd.f90` e `msk40spd.f90`, con lo stesso irrobustimento dei bordi dello spettro. Le note di rilascio parlano solo di stabilità della GUI MSK144.
- **JTDX**: non ha MSK144 né gli altri modi MS, quindi non c'è niente da prendere.
- **JTMS, ISCAT, JT6M**: **nessuna** modifica in nessuna fonte. ISCAT è stato tolto da WSJT-X e MSHV non tocca questi decoder da anni. Il codice NBMODES resta il riferimento.

## Proposte, in ordine di beneficio atteso

### 1. Irrobustire i bordi dello spettro e la ricerca di frequenza in MSK144/MSK40 (WSJT-X 3.3 + WS 3.2.0)
- **Fonte**: WSJTX/wsjtx `591214b0` (18/8/2026, «fix(msk): harden spectrum edge processing»), in `lib/msk144spd.f90`, `msk40spd.f90`, `msk144_freq_search.f90`, `msk40_freq_search.f90` e nel nuovo `lib/msk_spectrum.f90`, più il test `tests/unit/msk/test_msk_spectrum_edges.f90`. La versione ridotta di WS 3.2.0 si trova in `wsjtx.tgz` dentro `wsjtx-3.2.0_improved_PLUS_260908.tgz`, file `lib/msk144spd.f90` e `lib/msk40spd.f90`.
- **Cosa fa**:
  - (a) limita `ihlo/ihhi/illo/ilhi` a `[1,NFFT]`, perché con Ftol largo e Rx basso o alto si scriveva fuori dall'array;
  - (b) azzera l'interpolazione parabolica `deltah/deltal` quando il picco cade sul bordo o quando la curvatura non è valida;
  - (c) nella ricerca di frequenza inizializza `xmax/bestf/cs/xccs`, esce subito se `navg<=0` o se `if1>if2`, scarta i valori non finiti e prende il primo `ifr` come candidato (`ifr.eq.if1 .or. xb.gt.xmax`).
- **Dove in MSHV/NBMODES**:
  - `decodermsk144.cpp`: `dftool_msk144` (righe 106-122), `detectmsk144` (righe 747-764), la funzione SPD vicino alle righe 2104-2121 e la ricerca di frequenza vicino alle righe 1356-1425 (`xmax=0`, `if (xb > xmax)`, `cs/ccms` non scritti se nessun `xb>0`);
  - `decodermsk40.cpp`, righe 80-83, 223-241 e 1371-1388.
- **Beneficio per il port in C#**: in MSHV `nrxfreq` è fisso a 1500, quindi oggi i bordi non vengono superati. In YA-PING però un indice fuori limite fa **cadere il programma** (in C++ era solo un comportamento indefinito), e basta rendere variabile Rx o Ftol perché succeda. Va anche aggiunto `nrxfreq` alla cache di `dftool_msk144`, che oggi controlla solo `ntol` e `df`. Si evitano poi `cs/ccms` vecchi, rimasti da una chiamata precedente, con audio muto o pieno di NaN.
- **Rischio**: molto basso; le decodifiche sui segnali normali non cambiano.

### 2. Evitare la divisione per una mediana nulla e gli indici non inizializzati in `detectmsk144`/MSK40 (MSHV 2.76.8rc)
- **Fonte**: LZ2HV/MSHV `fdef9f8`, `src/HvDecoderMs/decodermsk144.cpp`, `detectmsk144`: aggiunto `indices[0]=0;` prima del ciclo `istp`.
- **Cosa fa**: quando `istp_real` è 0 o 1, `xmed=detmet[indices[istp_real/4]]` leggeva un indice non inizializzato.
- **Proposta per YA-PING**: in C# l'array nasce già a zero, ma resta il caso `xmed==0` con audio muto (TX, squelch, buffer vuoto), che dà `detmet/xmed` = Inf/NaN. Conviene proteggere `xmed` (per esempio con `if (istp_real<1 || xmed<=0) return;`) in tutti e quattro i punti: `decodermsk144.cpp` righe 792 e 2148, `decodermsk40.cpp` righe 272 e circa 1412. La 2.76.8 ha corretto solo il primo.
- **Rischio**: nullo.

### 3. Correzione di `msk144sync.f90`/`msk40sync.f90` in WSJT-X: da controllare, MSHV non risulta colpito
- **Fonte**: WSJTX/wsjtx `c7df4ace` (19/2/2026, K9AN, «Fix a bug in msk144sync.f90. Thanks to WA6BEV!»), poi `591214b0` per `msk40sync.f90`. La 3.0.1 non contiene ancora queste correzioni.
- **Cosa fa**: passava `xccs(1,id)` a un argomento dichiarato `xccs(0:NSPM-1)`. La correlazione veniva così scritta spostata di un campione, e per l'ultimo thread oltre la colonna. Di conseguenza i picchi di sync (`npklocs`) risultavano sfasati di un campione nelle medie di 2-7 trame.
- **MSHV** (ricerca di frequenza e picchi in `decodermsk144.cpp`, righe 1356-1447, e la funzione equivalente vicino alla riga 2003, `xccs_`) è un port a thread singolo con indici da 0 e non ripete l'errore. **Proposta**: tenerne conto solo come test di confronto. Se in YA-PING si confronta con WSJT-X 3.0.x, piccole differenze di T0 o SNR sulle medie possono venire da questo bug di WSJT-X e non dal port.

### 4. FSK441: secondo passaggio durante il TX e soglia adattiva (FSK441-PLUS, MIT)
- **Fonte**: github.com/Nythbran23/FSK441-PLUS (GW4WND, Rust, MIT, ultimo commit `6e3e98a` del 20/4/2026), file `src/fsk441rx/second_pass.rs`, `accumulator.rs`, `detector.rs` e `filter.rs`; commit `70c0a76` (v0.1.19, «p99 adaptive gate, weak-ping filter, burst dedup»), `4c411e9` (v0.1.20, «cross-period accumulation») e `4f8d641` (correzione dei falsi del secondo passaggio).
- **Già in NBMODES** (voce 150, `widgets/NbmFsk441Accum.hpp` e `decoderfsk441.cpp`, `nbm_fsk_probs_`): la somma dei ping deboli nello stesso periodo e il vincolo del QSO (pesi 2.5 e 0.15).
- **Non ancora presi**:
  - (a) il **secondo passaggio** sui ping sotto soglia, fatto nei 30 s di TX: confronta le probabilità dei 48 caratteri con circa 15 ipotesi di messaggio del QSO in corso e conferma un carattere solo se c'è energia propria sopra il rumore;
  - (b) la **soglia adattiva al 99° percentile** del rumore, con calibrazione automatica dopo circa 30 ping;
  - (c) l'eliminazione dei doppioni di burst;
  - (d) la somma fra periodi diversi.
- **Beneficio**: più QSO completati con ping molto corti. (a) si integra bene con la voce 210, il secondo motore «N» che è sul ramo `v210-fsk441-n` e non ancora unito.
- **Rischio**: medio, per le righe false, come già misurato in NBMODES sulla voce 210 (6 false su 123 sui sintetici). Le righe del secondo passaggio vanno marcate (come la «★») e non devono guidare l'auto-sequenza. La somma fra periodi va contro la regola di NBMODES «mai medie fra periodi» (voce 9e), quindi va tenuta spenta di serie o scartata. Si possono prendere solo le idee, con riscrittura (MIT, compatibile con GPLv3).

### 5. Cose minori da WSJT-X 3.3 (beneficio basso)
- `1fbe191e` (22/10/2026), `lib/genmsk_128_90.f90`: il tono singolo «@» (tune) usciva come simboli di canale lasciati dal messaggio precedente. Il generatore di MSHV (`HvMsPlayer/libsound/HvGenMsk/genmesage_msk.cpp`) non usa «@», quindi **non serve**. Torna utile solo se YA-PING genera un tono di accordo con quel sistema.
- In `genmsk_128_90.f90` (ramo 3.3) un messaggio non impacchettabile ora restituisce `itype=-1` e «*** bad message ***» invece di bit casuali. Sarebbe utile un controllo uguale nel TX MSK144 di YA-PING.
- `d4328170` (`lib/hspec.f90`): passa al decoder in tempo reale solo i campioni già scritti. In YA-PING va tenuto presente per il buffer circolare audio (rischio di decodificare campioni non ancora scritti).
- `c6e186d6`/`a70de72c`: `jt9 --stream` decodifica MSK144 man mano che arriva l'audio, utile come oracolo da riga di comando per i test in CI.

## Cose provate altrove da NON prendere
- **OSD su MSK144**: WSJT-X l'ha provato e spento (`08baa50a`/`e936a863`, 2/2020, «disable it for now»). MSK144plus v1 ha dato falsi positivi (vedi `MSK144_REFERENCE_PIPELINE.md` in Nythbran23/MSK144plus) e NBMODES voce 391 conferma: falsi sui ping veri. Resta il filtro `nharderror<18`, che MSHV ha già (`decodermsk144.cpp`, riga 1757).
- **Somma di soft-bit fra finestre o periodi in MSK144**: MSK144plus l'ha tolta nella v2 perché non portava benefici misurabili.

## Altri progetti utili come riferimento o per i test
- **alexander-sholohov/msk144rs** (RA9YER, Rust, GPLv3, `8c19ce2`/`72346db`, 2026): decoder MSK144 pulito che ricampiona a 12 kHz da qualsiasi frequenza (6k, 48k) e ha una versione WASM. Utile come **seconda opinione nei test** del port in C#. Dello stesso autore: `msk144decoder` (C++, console in streaming) e `msk144cudecoder` (CUDA).
- **Nythbran23/MSK144plus** (GPLv3, `cf03bdd`, 5/2026): port riga per riga di WSJT-X 3.0. `PROGRESS.md` elenca 8-9 WAV veri con il risultato atteso (K1JT 181211_120500, KD9VV 181211_120800, F5CT, G1PPA, ON8DM, LY3W, HB9RUZ, SM7OYP, SP9HWY). Utile come **elenco di regressione**. I WAV ufficiali sono in sourceforge.net/projects/wsjt/files/samples/MSK144/.
- **Attenzione**: i WAV di prova di PE1ITR (2017) sono nel **MSK144 v1** (sync `s8ms` diverso e niente LDPC 128,90), quindi i decoder attuali non li decodificano: vedi `PE1ITR_TEST_FILES.md` di MSK144plus. Non vanno usati come test di regressione MSK144. Per FSK441 invece vanno bene.
- **vu2cpl/mshv-macos-port**: il port per macOS non cambia nulla nei decoder MS rispetto alla 2.76.7.
- **wifi75/Aurora** (GPLv3, TypeScript): ha MSK144 allineato a WSJT-X 3.3, nessun modo MS vecchio e nessuna novità di decodifica.

## Link
- MSHV su SourceForge: https://sourceforge.net/projects/mshv/files/ (2.76.7 Full Source Code; README.txt con il changelog)
- MSHV su GitHub: https://github.com/LZ2HV/MSHV (2.76.8 rc030, `fdef9f8`)
- WSJT-X ufficiale: https://github.com/WSJTX/wsjtx (ramo `release/3.3`, commit `591214b0`, `c7df4ace`, `1fbe191e`, `d4328170`)
- WSJT-X 3.0.1: https://sourceforge.net/projects/wsjt/files/wsjtx-3.0.1/
- WS / WSJT-X Improved 3.2.0: https://sourceforge.net/projects/wsjt-x-improved/files/WSJT-X_v3.2.0/Source%20code/
- FSK441-PLUS: https://github.com/Nythbran23/FSK441-PLUS
- MSK144plus: https://github.com/Nythbran23/MSK144plus
- msk144rs: https://github.com/alexander-sholohov/msk144rs

Nota: l'API REST di GitHub per i singoli repository era bloccata in questa sessione; tutto è stato verificato con `git clone` (copie ridotte) e confronti diretti dei file.
