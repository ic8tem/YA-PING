// YA-PING - macro Tx1-Tx7 come MSHV e sequenza dei modi a testo libero (FSK441, JTMS, ISCAT, JT6M).
// Porting in C# di widgets/NbmFsk441Seq.cpp e NbmTxMacros.cpp di NBMODES-IC8TEM (voci 10, 148 e 427); macro di serie e
// segnaposto da MSHV 2.76 di LZ2HV (GPL v3): HvMakros::SetDefaultMacros* e HvTxW::DecodeMacros.
// Solo logica, niente finestre: la usa MshvWindow e la prova tests/ProvaSequenza. Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using YAPING.Dsp;

namespace YAPING.Seq
{
    /// <summary>Tipo di scambio delle macro per JTMS, FSK441, ISCAT e JT6M (come la finestra Macros di MSHV).</summary>
    public enum MacroKind { Report = 0, Grid = 1, Contest = 2 }

    /// <summary>Le due serie di sette macro e i valori che usano.</summary>
    public sealed class MsMacros
    {
        public int Region;                 // 0..2 = Regione IARU 1..3
        public MacroKind Kind = MacroKind.Report;
        public string[] A, B;              // A: JTMS, FSK441, ISCAT, JT6M; B: MSK144
        public string Rsq = "599";
        public int Serial = 1;             // %N, sale a ogni QSO nel log col tipo Contest
        public string Qrg = "";            // %QRG, 3 cifre dei kHz; vuoto = quelle della frequenza

        public const int MaxLen = 28;      // come MSHV

        public static string[] DefaultA(int region, MacroKind kind)
        {
            bool r1 = region <= 0 || region > 2;
            if (kind == MacroKind.Grid)
                return r1 ? new[] { "%T %M", "%T %M %G4", "%T %M RR %G4", "RRRR RRRR %M", "73 %M %G4", "CQ %M", "CQ %QRG %M" }
                          : new[] { "%T %M", "%T %M %G4", "RR %G4", "RRR", "73", "CQ %M", "CQ %QRG %M" };
            if (kind == MacroKind.Contest)   // in MSHV uguali per le tre regioni
                return new[] { "%T %M", "%T %M %R %N %G6", "%T %M R%R %N %G6", "RRRR RRRR %M", "73 %M", "CQ TEST %M", "CQ TEST %QRG %M" };
            return r1 ? new[] { "%T %M", "%T %M %R %R", "%T %M R%R R%R", "RRRR RRRR %M", "73 %M", "CQ %M", "CQ %QRG %M" }
                      : new[] { "%T %M", "%T %M %R", "R%R", "RRR", "73", "CQ %M", "CQ %QRG %M" };
        }

        /// <summary>«Standard» di MSHV per MSK144: gli stessi messaggi di sempre.</summary>
        public static string[] DefaultB() => new[] { "%T %M %G4", "%T %M %R", "%T %M R%R", "%T %M RR73", "%T %M 73", "CQ %M %G4", "CQ %QRG %M %G4" };

        /// <summary>Dalle impostazioni; una macro vuota o mancante vale quella di serie.</summary>
        public static MsMacros Load(Func<string, string> get)
        {
            var m = new MsMacros();
            if (int.TryParse(get("macro_regione"), out int r)) m.Region = Math.Max(0, Math.Min(2, r));
            if (int.TryParse(get("macro_tipo"), out int k)) m.Kind = (MacroKind)Math.Max(0, Math.Min(2, k));
            m.A = DefaultA(m.Region, m.Kind); m.B = DefaultB();
            for (int i = 0; i < 7; i++)
            {
                string a = Clean1(get("macro_a" + (i + 1))), b = Clean1(get("macro_b" + (i + 1)));
                if (a != "") m.A[i] = a;
                if (b != "") m.B[i] = b;
            }
            string q = (get("macro_rsq") ?? "").Trim(); if (RsqOk(q)) m.Rsq = q;
            if (int.TryParse(get("macro_numero"), out int n)) m.Serial = Math.Max(1, Math.Min(999, n));
            string g = (get("macro_qrg") ?? "").Trim(); if (Regex.IsMatch(g, "^[0-9]{3}$")) m.Qrg = g;
            return m;
        }

        /// <summary>Le macro uguali a quelle di serie si salvano vuote.</summary>
        public void Save(Action<string, string> set)
        {
            set("macro_regione", Region.ToString()); set("macro_tipo", ((int)Kind).ToString());
            string[] da = DefaultA(Region, Kind), db = DefaultB();
            for (int i = 0; i < 7; i++)
            {
                string a = Clean1(A[i]), b = Clean1(B[i]);
                set("macro_a" + (i + 1), a == da[i] ? "" : a);
                set("macro_b" + (i + 1), b == db[i] ? "" : b);
            }
            set("macro_rsq", RsqOk(Rsq) ? Rsq : "599");
            set("macro_numero", Math.Max(1, Math.Min(999, Serial)).ToString());
            set("macro_qrg", Qrg ?? "");
        }

        /// <summary>RSQ come lo controlla MSHV: R da 1 a 5, S e Q almeno 1.</summary>
        public static bool RsqOk(string s) => Regex.IsMatch(s ?? "", "^[1-5][1-9][1-9]$");
        static string Clean1(string s) => MsSeq.Simplify((s ?? "").ToUpperInvariant());
    }

    public sealed class MacroFields
    {
        public string MyCall = "", HisCall = "", Report = "", MyGrid = "", Qrg = "", Serial = "";
        public bool Grid6 = true;          // %G6 di 6 caratteri (serie A); MSHV lo taglia a 4 nella serie B
    }

    /// <summary>Quello che si legge in una riga, a parole intere (una riga puo' ripetere il messaggio o tagliarlo).</summary>
    public sealed class Received
    {
        public bool HasMy, HasHis, RReport, Rrr, S73, RGrid;
        public string Other = "", Report = "", Grid = "";
    }

    /// <summary>Che cosa fare dopo una riga ricevuta.</summary>
    public sealed class Step
    {
        public int Ntx;                    // 1..6 = messaggio da trasmettere ora; 0 = nessun cambio
        public string HisCall = "";        // nuovo corrispondente (vuoto = invariato)
        public string ReportRcvd = "";
        public bool QsoDone;               // lo scambio e' completo: si puo' scrivere nel log
        public bool StopTx;                // QSO finito
        public bool FromNet;               // l'ha capito la rete, non le parole esatte
        public string Why = "";            // in italiano, con segnaposto: e' anche la chiave della traduzione (WhyArgs = i valori)
        public object[] WhyArgs = new object[0];
        public bool Any => Ntx != 0 || QsoDone || StopTx;
    }

    public static class MsSeq
    {
        static readonly Regex ReReport = new Regex("^(R?)([2-5][6-9])$"), ReRrr = new Regex("^RRRR?$"),
            ReRsq = new Regex("^(R?)([1-5][1-9][1-9])$"), ReGrid = new Regex("^[A-R]{2}[0-9]{2}([A-X]{2})?$"), ReCall = new Regex("^[A-Z0-9/]{3,12}$");

        public static string Simplify(string s) => string.Join(" ", (s ?? "").Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Solo i caratteri che FSK441 e JT6M trasmettono; gli altri diventano spazi.</summary>
        public static string Clean(string s) => Keep(s, " .,?/#$");

        /// <summary>I caratteri che il modo trasmette davvero (JTMS e ISCAT: 0-9 A-Z spazio / . ? -).</summary>
        public static string CleanTx(string s, bool jtmsIscat) => jtmsIscat ? Keep(s, " /.?-") : Clean(s);

        static string Keep(string s, string extra)
        {
            var b = new StringBuilder();
            foreach (char c in (s ?? "").ToUpperInvariant()) b.Append(c >= '0' && c <= '9' || c >= 'A' && c <= 'Z' || extra.IndexOf(c) >= 0 ? c : ' ');
            return Simplify(b.ToString());
        }

        public static string BaseCall(string call)
        {
            string best = "";
            foreach (string p in (call ?? "").Trim().ToUpperInvariant().Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) if (p.Length > best.Length) best = p;
            return best;
        }

        public static bool SameCall(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && BaseCall(a) == BaseCall(b);

        public static bool LooksLikeCall(string t)
        {
            if (!ReCall.IsMatch(t) || ReGrid.IsMatch(t) || ReReport.IsMatch(t) || ReRrr.IsMatch(t)) return false;
            string b = BaseCall(t);
            return b.Length >= 3 && b.Any(char.IsDigit) && b.Any(char.IsLetter);
        }

        // ------------------------------------------------------------------ macro
        static string SuffixOf(string call, bool withDigit)
        {
            string c = call; int slash = c.IndexOf('/');
            if (slash >= 0 && slash < c.Length - 1 - slash) c = c.Substring(slash + 1);   // «OE/LZ2HV»: via il prefisso
            for (int i = 0; i < c.Length; i++) if (char.IsDigit(c[i])) return c.Substring(withDigit ? i : i + 1);
            return "";
        }

        /// <summary>Segnaposto di MSHV: %M %T %R %G4 %G6 %QRG %N %O %H %SO %SH. Senza corrispondente le macro col suo nominativo restano vuote.</summary>
        public static string Expand(string macro, MacroFields f)
        {
            string t = (macro ?? "").ToUpperInvariant(), my = (f.MyCall ?? "").Trim().ToUpperInvariant(), his = (f.HisCall ?? "").Trim().ToUpperInvariant();
            if (his == "" && (t.Contains("%T") || t.Contains("%H") || t.Contains("%SH"))) return "";
            string g = (f.MyGrid ?? "").Trim().ToUpperInvariant(), g4 = g.Length > 4 ? g.Substring(0, 4) : g, g6 = !f.Grid6 ? g4 : g.Length > 6 ? g.Substring(0, 6) : g;
            // prima i segnaposto lunghi, poi quelli che ne sono l'inizio
            t = t.Replace("%QRG", (f.Qrg ?? "").Trim()).Replace("%G6", g6).Replace("%G4", g4)
                 .Replace("%SO", SuffixOf(my, true)).Replace("%SH", SuffixOf(his, true)).Replace("%O", SuffixOf(my, false)).Replace("%H", SuffixOf(his, false))
                 .Replace("%M", my).Replace("%T", his).Replace("%R", (f.Report ?? "").Trim()).Replace("%N", (f.Serial ?? "").Trim());
            return Simplify(t);
        }

        /// <summary>I campi delle macro; col tipo Contest (solo serie A) %R e' l'RSQ scritto dall'operatore.</summary>
        public static MacroFields Fields(MsMacros m, bool serieA, string my, string his, string grid, string report, double freqMHz)
        {
            long hz = (long)Math.Round(freqMHz * 1e6);
            return new MacroFields
            {
                MyCall = my, HisCall = his, MyGrid = grid, Grid6 = serieA, Report = serieA && m.Kind == MacroKind.Contest ? m.Rsq : report,
                Serial = m.Serial.ToString("000"), Qrg = !string.IsNullOrEmpty(m.Qrg) ? m.Qrg : hz > 0 ? (hz / 1000 % 1000).ToString("000") : ""
            };
        }

        // ------------------------------------------------------------------ lettura a parole intere
        public static Received Parse(string text, string my, string his, MacroKind kind)
        {
            var r = new Received();
            string[] w = Clean(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool cq = w.Contains("CQ") || w.Contains("QRZ");
            for (int i = 0; i < w.Length; i++)
            {
                string t = w[i];
                if (SameCall(t, my))
                {
                    r.HasMy = true;
                    if (r.Other == "" && i + 1 < w.Length && LooksLikeCall(w[i + 1]) && !SameCall(w[i + 1], my)) r.Other = w[i + 1];
                    continue;
                }
                if (SameCall(t, his)) { r.HasHis = true; continue; }
                if (kind == MacroKind.Grid && t != "RR73" && ReGrid.IsMatch(t))
                {
                    bool rr = i > 0 && (w[i - 1] == "RR" || w[i - 1] == "R");
                    if (r.Grid == "" || rr && !r.RGrid) { r.Grid = t; r.RGrid = rr; }
                    continue;
                }
                var m = ReReport.Match(t);
                if (!m.Success && !cq && kind == MacroKind.Contest) m = ReRsq.Match(t);   // «CQ 155 K1ABC»: 155 e' una frequenza
                if (m.Success)
                {
                    bool rr = m.Groups[1].Value != "";
                    if (r.Report == "" || !r.RReport && rr) { r.Report = m.Groups[2].Value; r.RReport = rr; }   // a parita' vince la R
                    continue;
                }
                if (ReRrr.IsMatch(t)) r.Rrr = true;
                else if (t == "73") r.S73 = true;
                else if (t == "RR73") r.Rrr = r.S73 = true;
            }
            if (r.Other != "" && SameCall(r.Other, his)) r.HasHis = true;
            if (cq || !(r.HasMy || r.RGrid)) { r.Grid = ""; r.RGrid = false; }
            return r;
        }

        // ------------------------------------------------------------------ passo successivo, a parole esatte
        /// <summary>cur = messaggio in trasmissione (1..6). Tx1 chiamata, Tx2 rapporto, Tx3 R+rapporto, Tx4 RRR, Tx5 73, Tx6 CQ.</summary>
        public static Step Next(int cur, string text, string my, string his, MacroKind kind)
        {
            var s = new Step(); var r = Parse(text, my, his, kind);
            bool rep = r.Report != "" || r.Grid != "", rRep = r.Report != "" && r.RReport || r.RGrid;
            his = (his ?? "").Trim();
            if (his != "" && cur >= 1 && cur <= 5 && r.HasMy && r.Other != "" && !r.HasHis)
            {
                s.Why = "per me da {0}, ma il QSO è con {1}"; s.WhyArgs = new object[] { r.Other, his };
                return s;
            }
            s.ReportRcvd = r.Report;
            void Go(int n, string why, bool done = false) { s.Ntx = n; s.Why = why; s.QsoDone = done; }
            switch (cur)
            {
                case 1:
                    if (!r.HasHis) break;
                    if (rRep) Go(4, "R+rapporto ricevuto"); else if (rep) Go(3, "rapporto ricevuto"); else if (r.HasMy) Go(2, "risponde con i nominativi");
                    break;
                case 2:
                    if (r.Rrr) Go(5, "RRR ricevuto", true); else if (rRep) Go(4, "R+rapporto ricevuto"); else if (rep && r.HasHis) Go(3, "rapporto ricevuto");
                    break;
                case 3:
                    if (r.Rrr || r.S73 && r.HasHis) Go(5, r.Rrr ? "RRR ricevuto" : "73 ricevuto", true); else if (rRep) Go(4, "R+rapporto ricevuto");
                    break;
                case 4:
                    if (r.S73) { s.QsoDone = s.StopTx = true; s.Why = "73 ricevuto"; } else if (r.Rrr) Go(5, "RRR ricevuto", true);
                    break;
                case 5: if (r.S73) { s.StopTx = true; s.Why = "73 ricevuto"; } break;
                default:
                    if (r.HasMy && r.Other != "")
                    {
                        s.HisCall = r.Other;
                        if (rRep) Go(4, "risposta con R+rapporto"); else if (rep) Go(3, "risposta con rapporto"); else Go(2, "risposta al CQ");
                    }
                    break;
            }
            if (!s.Any) s.ReportRcvd = "";
            return s;
        }

        /// <summary>Doppio clic su una riga: chi chiamare e con quale messaggio.</summary>
        public static Step Pick(string text, string my, MacroKind kind)
        {
            var s = Next(6, text, my, "", kind);
            if (s.Ntx != 0) return s;
            string[] w = Clean(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // il testo arriva ripetuto e rovinato: vince il nominativo che ricorre di piu', a parita' il primo
            string Best(IEnumerable<string> l) => l.Where(c => !SameCall(c, my)).GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            var a = new List<string>();
            for (int i = 0; i < w.Length; i++)
                if (w[i] == "CQ" || w[i] == "QRZ")
                    for (int j = i + 1; j < w.Length && j <= i + 2; j++) if (LooksLikeCall(w[j])) { a.Add(w[j]); break; }
            string b = Best(a);
            if (b == "") b = Best(Enumerable.Range(1, Math.Max(0, w.Length - 1)).Where(i => LooksLikeCall(w[i - 1]) && LooksLikeCall(w[i])).Select(i => w[i]));
            if (b == "") b = Best(w.Where(LooksLikeCall));
            if (b != "") { s.HisCall = b; s.Ntx = 1; s.Why = "chiamo {0}"; s.WhyArgs = new object[] { b }; }
            return s;
        }

        // ------------------------------------------------------------------ parole esatte + rete
        /// <summary>Sotto questa sicurezza la rete non fa cambiare messaggio (scelta da tests/ProvaSequenza sui dati di verifica).</summary>
        public const double NetMin = 0.9;
        /// <summary>Una riga che per la rete non e' del QSO ferma le regole solo quando mancano i due nominativi.</summary>
        public const double NetVeto = 0.5;

        public static Step Decide(int cur, string text, string my, string his, MacroKind kind, MsMode mode, bool useNet = true, double min = NetMin, double veto = NetVeto)
        {
            var s = Next(cur, text, my, his, kind);
            his = (his ?? "").Trim();
            if (!useNet || his == "" || cur < 1 || cur > 4 || BaseCall(my).Length < 3) return s;
            if (!s.Any && s.Why != "") return s;                 // per me ma da un altro: decidono le regole
            var c = MsgNet.Classify(text, my, his, mode);
            if (s.Any)
            {
                var r = Parse(text, my, his, kind);
                if (!(r.HasMy && r.HasHis) && c.POther >= veto) return new Step { Why = "la riga non sembra del QSO con {0}", WhyArgs = new object[] { his } };
                return s;
            }
            if (c.P < min) return s;
            // come le regole: a Tx1 e per il «73» dopo il mio R+rapporto deve vedersi il suo nominativo, anche se rovinato
            bool his1 = MsgNet.Like(BaseCall(his), Clean(text)) >= 0.6;
            if (!his1 && (cur == 1 || cur == 2 && c.Kind == MsgKind.Report || cur == 3 && c.Kind == MsgKind.S73)) return s;
            return FromClass(cur, c, text, kind);
        }

        static Step FromClass(int cur, MsgClass c, string text, MacroKind kind)
        {
            var s = new Step { FromNet = true };
            var k = c.Kind;
            bool isGrid = kind == MacroKind.Grid;
            if (k == MsgKind.Grid) k = isGrid ? MsgKind.Report : MsgKind.Call;   // senza le macro del locatore e' solo una chiamata
            else if (k == MsgKind.RGrid) { if (!isGrid) return s; k = MsgKind.RReport; }
            else if (k == MsgKind.Report || k == MsgKind.RReport)
            {
                // un rapporto si conferma solo se le due cifre si leggono: la rete non le inventa
                s.ReportRcvd = ReadReport(text, k == MsgKind.RReport, kind == MacroKind.Contest);
                if (s.ReportRcvd == "")
                {
                    if (cur == 1 || cur == 2 && k == MsgKind.RReport) s.Why = "c'è un rapporto ma non si legge: aspetto il prossimo ping";
                    return s;
                }
            }
            void Go(int n, string why, bool done = false) { s.Ntx = n; s.Why = why; s.QsoDone = done; }
            switch (cur)
            {
                case 1:
                    if (k == MsgKind.RReport) Go(4, "R+rapporto capito"); else if (k == MsgKind.Report) Go(3, "rapporto capito"); else if (k == MsgKind.Call) Go(2, "risposta capita");
                    break;
                case 2:
                    if (k == MsgKind.Rrr) Go(5, "RRR capito", true); else if (k == MsgKind.RReport) Go(4, "R+rapporto capito"); else if (k == MsgKind.Report) Go(3, "rapporto capito");
                    break;
                case 3:
                    if (k == MsgKind.Rrr || k == MsgKind.S73) Go(5, k == MsgKind.Rrr ? "RRR capito" : "73 capito", true); else if (k == MsgKind.RReport) Go(4, "R+rapporto capito");
                    break;
                case 4:
                    if (k == MsgKind.S73) { s.QsoDone = s.StopTx = true; s.Why = "73 capito"; } else if (k == MsgKind.Rrr) Go(5, "RRR capito", true);
                    break;
            }
            if (!s.Any) s.ReportRcvd = "";
            return s;
        }

        /// <summary>Le cifre del rapporto lette nel testo rovinato: vince il valore piu' ripetuto; pari = illeggibile.</summary>
        public static string ReadReport(string text, bool withR, bool rsq)
        {
            string t = " " + Clean(text) + " "; int n = rsq ? 3 : 2;
            var v = new Dictionary<string, int>();
            for (int i = 1; i + n < t.Length; i++)
            {
                char a = t[i - 1], z = t[i + n];
                if (!(a == ' ' || a == 'R') || char.IsLetterOrDigit(z)) continue;
                if (withR && a != 'R') continue;
                string d = t.Substring(i, n);
                if (!(rsq ? MsMacros.RsqOk(d) : ReReport.IsMatch(d))) continue;
                v[d] = (v.TryGetValue(d, out int c) ? c : 0) + 1;
            }
            if (v.Count == 0) return "";
            int max = v.Values.Max(); var best = v.Where(x => x.Value == max).ToList();
            return best.Count == 1 ? best[0].Key : "";
        }
    }
}
