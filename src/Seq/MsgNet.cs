// YA-PING - rete neurale che capisce il tipo di messaggio in una riga rovinata di FSK441, JTMS, ISCAT o JT6M.
// Guarda quanto la riga somiglia ai messaggi che il corrispondente puo' mandare (nominativi noti: il mio e il suo) e da'
// una probabilita' a ognuno dei nove tipi. Piccola: 35 ingressi, 24 neuroni nascosti, meno di un millisecondo a riga.
// Pesi in MsgNetWeights.cs, generati da tests/ProvaSequenza (testi passati dai generatori e dai decoder veri di YA-PING,
// con rumore e ping simulati: NON registrazioni in aria). Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Linq;
using YAPING.Dsp;

namespace YAPING.Seq
{
    public enum MsgKind { Other = 0, Call = 1, Report = 2, RReport = 3, Grid = 4, RGrid = 5, Rrr = 6, S73 = 7, Cq = 8 }

    public struct MsgClass { public MsgKind Kind; public double P, POther; }

    public static partial class MsgNet
    {
        public const int NIn = 35, NHid = 24, NOut = 9;

        // caratteri minuscoli dei modelli: d = 2-5, s = 6-9, n = cifra, u = 1-9, l = A-R
        static bool Fits(char p, char c)
        {
            switch (p)
            {
                case 'd': return c >= '2' && c <= '5';
                case 's': return c >= '6' && c <= '9';
                case 'n': return c >= '0' && c <= '9';
                case 'u': return c >= '1' && c <= '9';
                case 'l': return c >= 'A' && c <= 'R';
                default: return p == c;
            }
        }

        /// <summary>Somiglianza 0..1 del modello col pezzo migliore del testo (distanza di Levenshtein a inizio e fine liberi).</summary>
        public static double Like(string p, string t)
        {
            int m = p.Length; if (m == 0) return 0;
            var d = new int[m + 1]; for (int i = 0; i <= m; i++) d[i] = i;
            int best = m;
            foreach (char c in t)
            {
                int diag = d[0]; d[0] = 0;
                for (int i = 1; i <= m; i++)
                {
                    int old = d[i];
                    d[i] = Math.Min(Math.Min(d[i], d[i - 1]) + 1, diag + (Fits(p[i - 1], c) ? 0 : 1));
                    diag = old;
                }
                if (d[m] < best) best = d[m];
            }
            return 1.0 - best / (double)m;
        }

        public static double[] Features(string text, string my, string his, MsMode mode)
        {
            string M = MsSeq.BaseCall(my), H = MsSeq.BaseCall(his), t = " " + MsSeq.Clean(text) + " ", mh = M + " " + H;
            string[] w = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var x = new double[NIn]; int k = 0;
            foreach (string p in new[] { M, H, mh + " ", mh + " ds", mh + " Rds", mh + " llnn", mh + " RR llnn", mh + " uuu ", mh + " Ruuu ", mh + " RRR", mh + " 73",
                                         "RRR", "RRRR " + H, "73 " + H, " 73 ", "CQ " + H, "CQ ", " ds ds ", " Rds Rds ", " RR llnn " }) x[k++] = Like(p, t);   // 20
            int others = 0, beforeHis = 0, afterMy = 0; var alien = new List<string>();
            bool Alien(string c) => MsSeq.LooksLikeCall(c) && Like(M, c) < 0.6 && Like(H, c) < 0.6 && Like(c, M) < 0.6 && Like(c, H) < 0.6;
            for (int i = 0; i < w.Length; i++)
            {
                if (!Alien(w[i])) continue;
                others++; alien.Add(w[i]);
                if (i + 1 < w.Length && Like(H, w[i + 1]) >= 0.7) beforeHis++;
                if (i > 0 && Like(M, w[i - 1]) >= 0.7) afterMy++;
            }
            double S(int n) => Math.Min(3, n) / 3.0;
            x[k++] = S(alien.Count == 0 ? 0 : alien.GroupBy(c => c).Max(g => g.Count()) - 1);   // un nominativo estraneo che si ripete non e' rumore
            x[k++] = S(others); x[k++] = S(beforeHis); x[k++] = S(afterMy); x[k++] = Math.Min(1, t.Length / 40.0);
            x[k++] = S(w.Count(a => a.Length == 2 && Fits('d', a[0]) && Fits('s', a[1])));
            x[k++] = S(w.Count(a => a.Length == 3 && a[0] == 'R' && Fits('d', a[1]) && Fits('s', a[2])));
            x[k++] = S(w.Count(a => a == "RRR" || a == "RRRR")); x[k++] = S(w.Count(a => a == "73")); x[k++] = S(w.Count(a => a == "CQ" || a == "QRZ"));
            x[k++] = S(w.Count(a => a.Length == 4 && a != "RR73" && Fits('l', a[0]) && Fits('l', a[1]) && Fits('n', a[2]) && Fits('n', a[3])));
            x[k + (mode == MsMode.FSK441 ? 0 : mode == MsMode.JTMS ? 1 : mode == MsMode.ISCAT ? 2 : 3)] = 1;
            return x;
        }

        public static double[] Run(double[] x, float[] w1, float[] b1, float[] w2, float[] b2)
        {
            var h = new double[NHid]; var y = new double[NOut];
            for (int j = 0; j < NHid; j++) { double s = b1[j]; for (int i = 0; i < NIn; i++) s += w1[j * NIn + i] * x[i]; h[j] = Math.Tanh(s); }
            double mx = double.MinValue;
            for (int j = 0; j < NOut; j++) { double s = b2[j]; for (int i = 0; i < NHid; i++) s += w2[j * NHid + i] * h[i]; y[j] = s; if (s > mx) mx = s; }
            double sum = 0; for (int j = 0; j < NOut; j++) sum += y[j] = Math.Exp(y[j] - mx);
            for (int j = 0; j < NOut; j++) y[j] /= sum;
            return y;
        }

        public static MsgClass Classify(string text, string my, string his, MsMode mode)
        {
            double[] y = Run(Features(text, my, his, mode), W1, B1, W2, B2);
            int b = 0; for (int j = 1; j < NOut; j++) if (y[j] > y[b]) b = j;
            return new MsgClass { Kind = (MsgKind)b, P = y[b], POther = y[0] };
        }
    }
}
