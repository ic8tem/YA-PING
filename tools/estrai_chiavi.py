#!/usr/bin/env python3
# YA-PING - elenco delle chiavi da tradurre e controllo dei file di lingua (da tools/estrai_chiavi.py di YA-MS).
#   python3 tools/estrai_chiavi.py                riscrive data/lingue/chiavi.txt
#   python3 tools/estrai_chiavi.py --controlla    controlla tutte le lingue senza scrivere niente (uscita 1 se c'e' un errore):
#       voci mancanti, di troppo, doppie, segnaposto o spazi ai bordi diversi, voci uguali all'italiano (solo avviso)
# Le chiavi sono i testi italiani passati a Lang.T, Lang.F, Frase e ai costruttori della finestra principale (HEADS), piu' EXTRA.
# Un testo nuovo non elencato qui si vede comunque in italiano; --prova-lingue (src/Ping/ProvaLingue.cs) lo trova nel programma acceso.
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIR = os.path.join(ROOT, "data", "lingue")
OUT = os.path.join(DIR, "chiavi.txt")

# chiamate che ricevono chiavi: quali argomenti (contati da 0; -1 = l'ultimo)
HEADS = {"Lang.T": [0], "Lang.F": [0], "new Frase": [0], "It": [0, 1], "Breve": [0]}
HEADS_PING = {"Stato": [0], "StopTx": [0], "LT": [0], "Tip": [1], "B": [0, 1], "TB": [0, 1], "Chk": [0, 2], "Num": [-1], "MI": [0]}
HEADS_OPZIONI = {"L": [0], "Note": [0]}

# sigle e nomi che si vedono uguali in tutte le lingue: niente voce nei file
UGUALI = {"☰ ▾", "2D", "1D", "D1", "D2", "0 dB", "NB2", "SWL", "Sh", "Monitor", "Watchdog TX", "Auto Seq", "Tx CQ", "Vol RX", "Vol TX", "AGC",
          "PTT", "MHz", "TX", "TX RSQ", "QRG (kHz)", "Tx", "Tx1", "RMOB", "JTMS, FSK441, ISCAT, JT6M", "Rx", "F Tol", "T/R", "°",
          "DX de DK5EW-#:  144360.0  IC8TEM   JN48<>JN70 -12 dB   2133Z", "YA-ROT", "PstRotator"}

# testi passati a Lang come variabili (valori che arrivano dai dati o dal modello)
EXTRA = [
    "FONTE", "RILIEVO", "SCELTA", "PROCEDURA", "NOTA", "ATTENZIONE",   # etichette dei blocchi della spiegazione e del manuale d'uso (Lang.T(tag))
    "Sorgente Antielio",                          # Catalog.cs: nome dello sciame ANT
    "Hot A", "Hot B", "Limite A", "Limite B",     # MsModel.cs: HotPoint.Label
    # Theme.cs: Tema.Names (schemi di colori)
    "Chiaro", "Notte", "Nero", "Pastello azzurro", "Pastello arancione", "Pastello acquamarina", "Pastello verde",
    "Pastello rosa", "Pastello lilla", "Pastello indaco", "Pastello marrone", "Scia meteorica",
    # MsSpots.cs: MsCollector.Defaults (nomi e note delle sessioni telnet) e stati di TelnetSession
    "DX cluster a scelta", "Reverse Beacon Network", "Cluster con PSKReporter",
    "Cluster scelto dall'utente. Su ON0DXK le bande VHF sono filtrate: si abilitano con set/filter dxbm/pass 6 (poi 4, 2...). Altro esempio: hamqth.com 7300.",
    "RBN: porta 7000 = CW e RTTY, porta 7001 = FT8. Login con il solo nominativo. Gli skimmer RBN raramente decodificano i modi MS: serve soprattutto per gli spot con <MS> nel commento.",
    "Cluster di DM4X con gli spot di PSKReporter (dm4x.ddns.net, porta 8500): qui arrivano le decodifiche MSK144 di WSJT-X e MSHV. In alternativa HamAlert (hamalert.org 7300, serve un account con i trigger).",
    "Non connesso", "Disconnesso", "Chiuso", "Nuovo tentativo tra 30 s", "Indirizzo mancante", "Manca il nominativo per il login",
    # PskMqtt.cs: stati della connessione MQTT (PskMqtt.StateKey)
    "Connessione a {0}...", "Connesso: {0} argomenti", "Errore: {0}", "Riconnessione tra {0} s",
    # MainWindow.Crediti.cs: descrizioni dei crediti (Credit.What) e licenze da tradurre (CreditLicT)
    "La fonte principale: geometria del meteor scatter, Hot A e Hot B, elevazione d'antenna e attenuazione di tratta.",
    'Il concetto di efficienza dello sciame, da cui nasce il calcolo di YA-MS.',
    "Il calcolatore di partenza dell'efficienza per direzioni e i suoi valori di prova.",
    'Le regole λ³ e λ² della previsione sperimentale, il punto medio della tratta e la direzione migliore.',
    'La diffusione a cono, la scelta tra Hot A e Hot B e il caso di prova Amburgo - Barcellona usato per collaudare il modello.',
    "La formula della direzione migliore usata nella riga di confronto del Calcolo dell'efficienza.",
    "Il guadagno in funzione della lunghezza del boom e l'apertura del lobo d'antenna.",
    "La perdita delle scie sottodense, l'angolo beta tra scia e tratta e il raggio iniziale della scia.",
    'Il calendario degli sciami: periodi, massimi, radianti, velocità e ZHR.',
    'Il catalogo degli sciami stabiliti, per il confronto dei radianti nella linguetta Sciami.',
    'Flusso e ZHR misurati degli sciami e traiettorie del giorno.',
    'Il flusso orario delle meteore, base della previsione sperimentale.',
    'Il conteggio delle meteore in diretta.',
    'I conteggi HRO mensili del Giappone (fari JA2SDA, JE3AKE, JJ1RLQ).',
    'Il conteggio automatico in diretta dei fari giapponesi a 53 MHz.',
    'I profili di temperatura e umidità per la rifrazione troposferica facoltativa.',
    "La formula della rifrattività e l'atmosfera di riferimento.",
    'Le mappe dei radianti misurate dal radar canadese.',
    'I conteggi radio orari degli osservatori amatoriali.',
    'Posizione del trasmettitore, settori e tempi del fascio.',
    'Gli spot e le stazioni in ascolto del Traffico in diretta, e il rimando dei rapporti.',
    'Gli spot della Raccolta dati.',
    "L'archivio dei nominativi e dei locator, aggiornato ogni 12 ore.",
    'Il locator dei nominativi che mancano nel CALL3.',
    'Il file grid_data.bin dei locator, usato come ultimo livello per i locator mancanti.',
    'Il protocollo UDP con cui YA-MS riceve le decodifiche, anche da JTDX e MSHV.',
    'Il riferimento per la posizione degli hot spot ai lati della tratta.',
    'Un confronto per la previsione degli sciami.',
    'Il riferimento per la grafica della volta celeste.',
    'Lo scambio cifrato dei messaggi tra gli utenti di YA-MS.',
    'Le coste e i confini delle mappe.',
    "L'interfaccia multipiattaforma (Windows, Linux, Mac) e l'ambiente di esecuzione.",
    "Il carattere dell'interfaccia.",
    'fonte citata',
    'solo idee e formule, nessun codice',
    "dati dell'ente, citati",
    'dati pubblici, citazione richiesta',
    'servizio pubblico gratuito',
    'dominio pubblico',
    # MainWindow.Crediti.cs aggiunti dopo
    "L'ellissoide della Terra (semiasse e schiacciamento).", "Distanze, azimut e punti della tratta sulla geodetica dell'ellissoide WGS84.",
    # MainWindow.Crediti.cs: titoli e autori con parole italiane (Credit.Title e Credit.Who; gli altri sono nomi propri)
    'Costantino Cerrotta IC8TEM e Gianluigi "Gigi" Sartori IV3GTH, in memoria di Angelo Farina IZ8IBB', "Jens DF5HC; formula di DH9GCD",
    "Antenne Yagi", "Attenuazione di tratta", "Denis Vida e collaboratori", "Radar meteorico di Collm", "Università di Lipsia (LIM) e IAP Kühlungsborn",
    "Radar meteorico di Sodankylä", "IPRMO, file RMOJ", "International Project for Radio Meteor Observations e gli osservatori HRO giapponesi",
    "HRO di Ogaki (HROFFT)", "Stazione HRO di Ogaki; fari JA2SDA (Toyokawa) e JE3AKE (Otsu)", "Open-Meteo e modello GFS",
    "Unione Internazionale delle Telecomunicazioni", "University of Western Ontario e NASA Meteoroid Environment Office",
    "Pierre Terrier e gli osservatori di Radio Meteor Observatories On Line", "Philip Gladstone N1DQ; flusso MQTT di Tom M0LTE",
    "Reverse Beacon Network e DX cluster", "RBN; cluster DM4X e ON0DXK", "Locator per nominativo", "Il gruppo di sviluppo di JTDX",
    "Joe Taylor K1JT e il gruppo WSJT", "Broker MQTT pubblici", "GeographicLib e GeographicLib.NET", "Charles F. F. Karney; i collaboratori di GeographicLib.NET",
    "Foto della schermata di avvio", "Avalonia UI 11.2.3, .NET 8 e .NET 6", "Il gruppo di Avalonia UI; Microsoft e .NET Foundation", "Carattere Inter",
    "per il confronto continuo sulla materia del meteor scatter", "per l'idea del software previsionale e per le richieste in itinere",   # Thanks
    # Ping: valori mostrati con Lang.T di una variabile
    "Non ancora disponibile in questa versione.",   # MshvWindow.Tappa2
    "Clic sinistro su un ping: lo decodifica con la finestra stretta; clic destro: finestra doppia",   # MsPanel.Aiuto
    "Attività di banda", "Frequenza RX", "AGC", "Vol RX",
    "Nessuno", "predefinito",                       # HotSpots.cs: RotorLink.Names; nome dell'ingresso audio
    "Stazione", "Radio e audio", "Modi e frequenze", "Macro", "Tratta e sciami", "Rotore", "Log e rete",   # OptionsWindow.Pagine
    "Regione 1", "Regione 2", "Regione 3", "Rapporto", "Locatore", "RSQ e numero", "JTMS, FSK441, ISCAT, JT6M",
    "Numero: efficienza in percento. Lettera: lato della tratta, A a sinistra e B a destra. Righe azzurre: formula di DH9GCD.",   # MainWindow.cs: abBreve
    # src/Dsp/Tx/MsTxGen.cs: errori che la finestra puo' mostrare
    "messaggio non codificabile", "JT6M: messaggio troppo lungo (massimo 57 caratteri)", "*** bad message *** (piu' di 50 caratteri)",
    "*** bad message *** (MSK40: serve «<CALL1 CALL2> rapporto» con -03 +00 +03 +06 +10 +13 +16, R..., RRR, 73)",
    "*** bad message *** (sarebbe trasmesso come «{0}»)",
]


HEADER = """# YA-PING - chiavi da tradurre (testi italiani dell'interfaccia). File generato da tools/estrai_chiavi.py: non modificare a mano.
# Ogni file di traduzione data/lingue/<codice>.txt (UTF-8) ha una voce per riga:
#     <chiave italiana><TAB><traduzione>
# Le righe che iniziano con # sono commenti. In entrambe le colonne la sequenza \\n (due caratteri) indica un a capo.
# I segnaposto {0}, {1}, ... (anche con formato, es. {0:F1}, {3:+0;-0}) vanno mantenuti nella traduzione, nell'ordine che serve alla lingua.
# Non tradurre: sigle degli sciami, nominativi, locator, unita' di misura (km, dB, MHz, λ), nomi propri, nomi di file.
# Voce mancante o traduzione vuota: il programma mostra il testo italiano.
"""
ESC = {"n": "\n", "t": "\t", "r": "\r", "0": "\0"}


def tokens(s):
    """Spezza il C# in ("s", testo, posizione), ("p", carattere, posizione) o ("w", parola, posizione); salta commenti e caratteri."""
    i, n = 0, len(s)
    while i < n:
        c = s[i]
        if s.startswith("//", i):
            j = s.find("\n", i); i = n if j < 0 else j
        elif s.startswith("/*", i):
            j = s.find("*/", i); i = n if j < 0 else j + 2
        elif c == "'":
            j = i + 1
            while s[j] != "'":
                j += 2 if s[j] == "\\" else 1
            i = j + 1
        elif c == '"' or s.startswith('@"', i):
            verb, p, out = c == "@", i, []
            j = i + (2 if verb else 1)
            while True:
                if verb and s[j] == '"':
                    if s[j + 1] != '"':
                        break
                    out.append('"'); j += 2
                elif not verb and s[j] == "\\":
                    e = s[j + 1]
                    if e == "u":
                        out.append(chr(int(s[j + 2:j + 6], 16))); j += 6
                    else:
                        out.append(ESC.get(e, e)); j += 2
                elif not verb and s[j] == '"':
                    break
                else:
                    out.append(s[j]); j += 1
            yield ("s", "".join(out), p); i = j + 1
        elif c.isalnum() or c == "_":
            j = i
            while j < n and (s[j].isalnum() or s[j] in "_."):
                j += 1
            yield ("w", s[i:j], i); i = j
        else:
            if not c.isspace():
                yield ("p", c, i)
            i += 1


def scan(path, keys):
    s = open(path, encoding="utf-8-sig").read()
    heads = dict(HEADS)
    if path.endswith("MshvWindow.cs"):
        heads.update(HEADS_PING)
    if path.endswith("OptionsWindow.cs"):
        heads.update(HEADS_OPZIONI)
    t = list(tokens(s))
    for k in range(len(t) - 1):
        if t[k][0] != "w" or t[k + 1][:2] != ("p", "("):
            continue
        name = t[k][1]
        if k and t[k - 1][:2] == ("w", "new"):
            name = "new " + name
        if name not in heads or (k and t[k - 1][0] == "w" and t[k - 1][1] in ("string", "void", "Button", "ToggleButton", "CheckBox", "TextBlock", "NumericUpDown", "MenuItem", "Frase")):
            continue
        # argomenti: solo le stringhe scritte direttamente nella chiamata; quelle unite da + sono una sola
        args, cur, depth, j, join = [], [], 0, k + 2, False
        while True:
            kind, v, _ = t[j]
            if kind == "p" and v in "([{":
                depth += 1
            elif kind == "p" and v in ")]}":
                if depth == 0:
                    break
                depth -= 1
            elif depth == 0 and kind == "p" and v == ",":
                args.append(cur); cur = []; join = False
            elif depth == 0 and kind == "s":
                if join and cur:
                    cur[-1] += v
                else:
                    cur.append(v)
            join = depth == 0 and kind == "p" and v == "+" and t[j - 1][0] == "s"
            j += 1
        args.append(cur)
        for a in heads[name]:
            if a < len(args):
                keys.update(args[a])
    if path.endswith("OptionsWindow.cs"):   # Form(("etichetta", controllo), ...)
        for k in range(len(t) - 3):
            if t[k][:2] == ("p", "(") and t[k + 1][0] == "s" and t[k + 2][:2] == ("p", ",") and t[k + 3][0] == "w" and k and t[k - 1][0] == "p":
                keys.add(t[k + 1][1])
    if path.endswith("MsSeq.cs"):           # Why = "..." e Go(n, "...") oppure Go(n, x ? "..." : "...")
        for m in re.finditer(r'Why = ("[^"]+")|Go\(\d, (?:[^"()]*\? )?("[^"]+")(?: : ("[^"]+"))?', s):
            keys.update(g[1:-1] for g in m.groups() if g)


def shower_names():
    for raw in open(os.path.join(ROOT, "data", "sciami.csv"), encoding="utf-8-sig"):
        c = raw.strip().split(";")
        if raw.strip() and not raw.startswith(("#", "codice")) and len(c) >= 15 and c[1].strip():
            yield c[1].strip()


def escape(k):
    return k.replace("\n", "\\n")


def all_keys():
    keys = set()
    for path in sorted(glob.glob(os.path.join(ROOT, "src", "**", "*.cs"), recursive=True)):
        scan(path, keys)
    keys.update(shower_names()); keys.update(EXTRA)
    return sorted(escape(k) for k in keys if k.strip() and k not in UGUALI and re.search(r"[^\W\d_]", k))


def check(keys):
    want, bad, ph = set(keys), 0, re.compile(r"\{\d+[^{}]*\}")
    codes = re.findall(r'new\[\] \{ "([a-z-]+)", "[^"]+" \}', open(os.path.join(ROOT, "src", "UI", "Lang.cs"), encoding="utf-8-sig").read().split("Cultures")[0])
    for code in codes:
        if code == "it":
            continue
        got, err, same = {}, [], []
        for nr, raw in enumerate(open(os.path.join(DIR, code + ".txt"), encoding="utf-8-sig"), 1):
            l = raw.rstrip("\r\n")
            if not l or l.startswith("#"):
                continue
            if l.count("\t") != 1:
                err.append("riga %d: serve un solo TAB" % nr); continue
            k, v = l.split("\t")
            if k in got:
                err.append("doppia: " + k)
            got[k] = v
            if sorted(ph.findall(k)) != sorted(ph.findall(v)) and set(ph.findall(k)) != set(ph.findall(v)):
                err.append("segnaposto: %s -> %s" % (k, v))
            if (k[:1] == " ") != (v[:1] == " ") or (k[-1:] == " ") != (v[-1:] == " "):
                err.append("spazi ai bordi: %r -> %r" % (k, v))
            if k == v:
                same.append(k)
        err += ["manca: " + k for k in keys if not got.get(k, "").strip()] + ["di troppo: " + k for k in got if k not in want]
        print("%-6s %d voci, %d errori, %d uguali all'italiano" % (code, len(got), len(err), len(same)))
        for e in err:
            print("   " + e)
        if "--uguali" in sys.argv:
            for k in same:
                print("   uguale: " + k)
        bad += len(err)
    if sorted(l.rstrip("\n") for l in open(OUT, encoding="utf-8") if not l.startswith("#") and l.strip()) != sorted(keys):
        print("chiavi.txt non e' aggiornato: rilancia senza --controlla"); bad += 1
    return bad


if __name__ == "__main__":
    k = all_keys()
    if "--controlla" in sys.argv:
        sys.exit(1 if check(k) else 0)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(HEADER + "\n".join(k) + "\n")
    print("%d chiavi" % len(k))
