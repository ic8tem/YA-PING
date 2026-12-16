// YA-PING - porting in C# di widgets/NbmFsk441Accum.hpp di NBMODES-IC8TEM (GPLv3; idee da FSK441-PLUS di GW4WND,
// licenza MIT, riscritte), usato dal decoder FSK441 di MSHV (Hrisimir Hristov LZ2HV, GPLv3) nella copia con le
// modifiche IC8TEM. Licenza GNU GPL v3 o successiva.
// Somma dei ping FSK441 deboli dello stesso periodo e vincolo del QSO (righe con la colonna 8 = "a").
using System;
using System.Collections.Generic;

namespace YAPING.Dsp.MsOld
{
    internal static class Fsk441Accum
    {
        // caratteri FSK441 di MSHV: indice = 16*dit0 + 4*dit1 + dit2
        const string charset48 = " 123456789.,?/# $ABCD FGHIJKLMNOPQRSTUVWXY 0EZ*!";
        // gli stessi senza doppioni: la somma lavora su questi 45
        const string alphabet = " 123456789.,?/#$ABCDFGHIJKLMNOPQRSTUVWXY0EZ*!";
        public const int kN = 45;

        static int alphaIndex(char c)
        {
            if (c == '\0') return -1;
            int p = alphabet.IndexOf(char.ToUpperInvariant(c));
            return p;
        }

        // probabilita' dei caratteri dalle energie dei 4 toni dei 3 dit
        public static float[] charProbs(double[] e0, double[] e1, double[] e2)
        {
            double[] p0 = new double[4], p1 = new double[4], p2 = new double[4];
            norm(e0, p0); norm(e1, p1); norm(e2, p2);
            float[] @out = new float[kN];
            double tot = 0;
            for (int c = 0; c < 48; ++c)
            {
                double p = p0[c / 16] * p1[(c / 4) % 4] * p2[c % 4];
                int a = alphaIndex(charset48[c]);
                @out[a] += (float)p;
                tot += p;
            }
            if (tot > 1e-30) for (int k = 0; k < kN; k++) @out[k] = (float)(@out[k] / tot);
            return @out;
        }

        static void norm(double[] e, double[] p)
        {
            double t = Math.Max(1e-30, e[0] + e[1] + e[2] + e[3]);
            for (int k = 0; k < 4; ++k) p[k] = Math.Max(0.0, e[k]) / t;
        }

        public sealed class Fragment
        {
            public List<float[]> probs = new List<float[]>();
            public double weight = 1.0;   // CCF di chk441
            public double df = 0.0;
            public double t = 0.0;
            public int ms = 0;
            public int db = 0;
            public double f0 = 0.0;
        }

        public sealed class Constraint
        {
            public bool active = false;
            public bool[] valid = new bool[kN];
            public string my = "", his = "";
        }

        static string upperTrim(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s) if (!IsSpace(c)) sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\v' || c == '\f';
        static bool IsAlpha(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        static bool IsDigit(char c) => c >= '0' && c <= '9';

        // attivo solo con entrambi i nominativi (almeno 3 caratteri ciascuno)
        public static Constraint makeConstraint(string myCall, string hisCall)
        {
            var c = new Constraint();
            c.my = upperTrim(myCall);
            c.his = upperTrim(hisCall);
            if (c.my.Length < 3 || c.his.Length < 3 || c.my == c.his) return c;
            var msgs = new List<string> { c.his + ' ' + c.my, c.my + ' ' + c.his, "CQ " + c.his, "RRR", "73" };
            for (char d1 = '2'; d1 <= '5'; ++d1)
                for (char d2 = '6'; d2 <= '9'; ++d2)
                    msgs.Add(c.my + ' ' + c.his + ' ' + d1 + d2 + " R" + d1 + d2);
            foreach (var m in msgs)
                foreach (char ch in m)
                {
                    int a = alphaIndex(ch);
                    if (a >= 0) c.valid[a] = true;
                }
            c.active = true;
            return c;
        }

        static void applyConstraint(Constraint c, float[] p)
        {
            if (!c.active) return;
            for (int k = 0; k < kN; ++k) p[k] *= c.valid[k] ? 2.5f : 0.15f;
        }

        sealed class Params
        {
            public double dfTol = 40.0;
            public double confMin = 0.15;
            public int minPeriod = 3;
            public int maxPeriod = 28;
            public int maxFragments = 8;
            public int maxChars = 46;
            public double meanConfMin = 0.25;
            public double pingGap = 0.5;
            public int minPings = 2;
            public int minConfirmed = 4;
            public double maxUncovered = 0.25;
            public double maxGarbage = 0.25;
        }

        public sealed class Result
        {
            public string text = "";
            public int fragments, period;
            public double meanConf, df, t, f0;
            public int ms, db;
        }

        struct Pos { public int j; public float a; public float[] p; public int id; public int ping; }

        static double dot(float[] x, float[] y)
        {
            double s = 0;
            for (int k = 0; k < kN; ++k) s += (double)x[k] * y[k];
            return s;
        }

        static List<string> tokens(string s)
        {
            var @out = new List<string>();
            var cur = new System.Text.StringBuilder();
            foreach (char c in s)
                if (c == ' ') { if (cur.Length > 0) @out.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            if (cur.Length > 0) @out.Add(cur.ToString());
            return @out;
        }

        static bool looksLikeCall(string t)
        {
            if (t.Length < 3 || t.Length > 12) return false;
            bool letter = false, digit = false;
            foreach (char c in t)
            {
                if (IsAlpha(c)) letter = true;
                else if (IsDigit(c)) digit = true;
                else if (c != '/') return false;
            }
            return letter && digit;
        }

        static List<string> cyclicTokens(string cycle)
        {
            int sp = cycle.IndexOf(' ');
            if (sp < 0) return new List<string> { cycle };
            string rot = cycle.Substring(sp + 1) + cycle.Substring(0, sp + 1);
            return tokens(rot);
        }

        static string rotateForDisplay(string cycle, Constraint c)
        {
            int n = cycle.Length;
            if (cycle.IndexOf(' ') < 0) return cycle;
            var starts = new List<int>();
            for (int i = 0; i < n; ++i)
                if (cycle[i] != ' ' && cycle[(i + n - 1) % n] == ' ') starts.Add(i);
            if (starts.Count == 0) return cycle;
            Func<int, string> from = i => cycle.Substring(i) + cycle.Substring(0, i);
            Func<int, string> firstWord = i => tokens(from(i))[0];
            foreach (int i in starts) if (c.active && firstWord(i) == c.my) return from(i);
            foreach (int i in starts) if (firstWord(i) == "CQ") return from(i);
            foreach (int i in starts)
            {
                var w = tokens(from(i));
                if (w.Count >= 2 && looksLikeCall(w[0]) && looksLikeCall(w[1])) return from(i);
            }
            return from(starts[0]);
        }

        // ordinamento stabile (std::sort di libstdc++ sotto i 17 elementi e' un insertion sort)
        static void StableSort<T>(List<T> a, Comparison<T> less)
        {
            for (int i = 1; i < a.Count; i++)
            {
                T v = a[i];
                int j = i - 1;
                while (j >= 0 && less(v, a[j]) < 0) { a[j + 1] = a[j]; j--; }
                a[j + 1] = v;
            }
        }

        static bool accumulateGroup(List<Fragment> group, Constraint c, Params prm, out Result @out)
        {
            @out = null;
            group = new List<Fragment>(group);
            StableSort(group, (a, b) => a.weight > b.weight ? -1 : 0);
            if (group.Count > prm.maxFragments) group.RemoveRange(prm.maxFragments, group.Count - prm.maxFragments);
            if (group.Count < 2) return false;
            double wmax = Math.Max(1e-9, group[0].weight);
            int[] pingOf = new int[group.Count];
            {
                var byT = new List<int>();
                for (int f = 0; f < group.Count; ++f) byT.Add(f);
                StableSort(byT, (a, b) => group[a].t < group[b].t ? -1 : 0);
                int id = 0;
                for (int i = 0; i < byT.Count; ++i)
                {
                    if (i > 0 && group[byT[i]].t - group[byT[i - 1]].t > prm.pingGap) ++id;
                    pingOf[byT[i]] = id;
                }
            }
            var pos = new List<Pos>[group.Count];
            for (int f = 0; f < group.Count; ++f)
            {
                pos[f] = new List<Pos>();
                double w = Math.Pow(group[f].weight / wmax, 2);
                int n = Math.Min(group[f].probs.Count, prm.maxChars);
                for (int j = 0; j < n; ++j)
                {
                    float[] p = group[f].probs[j];
                    float conf = p[0];
                    for (int k = 1; k < kN; k++) if (p[k] > conf) conf = p[k];
                    if (conf >= prm.confMin) pos[f].Add(new Pos { j = j, a = (float)(w * conf), p = p, id = 0, ping = pingOf[f] });
                }
            }
            if (pos[0].Count == 0) return false;
            int nAll = 0;
            var allP = new List<float[]>();
            var allA = new List<float>();
            for (int f = 0; f < group.Count; f++)
                for (int q = 0; q < pos[f].Count; q++)
                {
                    var v = pos[f][q]; v.id = nAll++; pos[f][q] = v;
                    allP.Add(v.p); allA.Add(v.a);
                }
            float[] table = new float[nAll * nAll];
            for (int x = 0; x < nAll; ++x)
                for (int y = x + 1; y < nAll; ++y)
                {
                    double r = Math.Max(1e-6, kN * dot(allP[x], allP[y]));
                    float v = (float)((double)allA[x] * allA[y] * Math.Max(-4.0, Math.Min(4.0, Math.Log(r))));
                    table[x * nAll + y] = v;
                    table[y * nAll + x] = v;
                }
            int bestP = 0, bestUsed = 0;
            double bestScore = 0;
            List<Pos>[] bestBins = null;
            List<int> bestUsedIdx = null;
            int pmax = Math.Max(prm.minPeriod, prm.maxPeriod);
            for (int P = prm.minPeriod; P <= pmax; ++P)
            {
                var bins = new List<Pos>[P];
                for (int b = 0; b < P; b++) bins[b] = new List<Pos>();
                double score = 0;
                var used = new List<int>();
                for (int f = 0; f < group.Count; ++f)
                {
                    var ps = pos[f];
                    if (ps.Count == 0) continue;
                    int off = 0;
                    if (f > 0)
                    {
                        double best = 0;
                        off = -1;
                        for (int o = 0; o < P; ++o)
                        {
                            double g = 0;
                            foreach (var q in ps)
                                foreach (var e in bins[(q.j + o) % P]) g += (double)table[q.id * nAll + e.id];
                            if (g > best) { best = g; off = o; }
                        }
                        if (off < 0) continue;
                    }
                    foreach (var q in ps)
                    {
                        var sl = bins[(q.j + off) % P];
                        foreach (var e in sl) score += (double)table[q.id * nAll + e.id];
                        sl.Add(q);
                    }
                    used.Add(f);
                }
                if (used.Count >= 2 && score > bestScore * 1.03)
                {
                    bestScore = score;
                    bestP = P;
                    bestBins = bins;
                    bestUsed = used.Count;
                    bestUsedIdx = used;
                }
            }
            if (bestP == 0 || bestScore <= 0) return false;
            {
                var ids = new List<int>();
                foreach (int f in bestUsedIdx) ids.Add(pingOf[f]);
                ids.Sort();
                int uniq = 0;
                for (int i = 0; i < ids.Count; i++) if (i == 0 || ids[i] != ids[i - 1]) uniq++;
                if (uniq < prm.minPings) return false;
            }
            int confirmed = 0;
            char[] cycle = new char[bestP];
            for (int k = 0; k < bestP; k++) cycle[k] = '_';
            double confSum = 0;
            int covered = 0, garbage = 0;
            for (int k = 0; k < bestP; ++k)
            {
                if (bestBins[k].Count == 0) continue;
                float[] p = new float[kN];
                foreach (var e in bestBins[k]) for (int m = 0; m < kN; ++m) p[m] += e.a * e.p[m];
                double tot = 0;
                foreach (float v in p) tot += v;
                if (tot <= 1e-30) continue;
                int b0 = 0;
                for (int m = 1; m < kN; ++m) if (p[m] > p[b0]) b0 = m;
                double second = 0;
                for (int m = 0; m < kN; ++m) if (m != b0) second = Math.Max(second, (double)p[m]);
                double conf = (p[b0] - second) / tot;
                char ab0 = alphabet[b0];
                if (!(IsAlpha(ab0) || IsDigit(ab0)) && ab0 != ' ' && ab0 != '/') ++garbage;
                applyConstraint(c, p);
                int bb = 0;
                for (int m = 1; m < kN; ++m) if (p[m] > p[bb]) bb = m;
                cycle[k] = alphabet[bb];
                {
                    var agreeing = new List<int>();
                    foreach (var e in bestBins[k])
                    {
                        int am = 0;
                        for (int m = 1; m < kN; m++) if (e.p[m] > e.p[am]) am = m;
                        if (am == bb) agreeing.Add(e.ping);
                    }
                    agreeing.Sort();
                    int uniq = 0;
                    for (int i = 0; i < agreeing.Count; i++) if (i == 0 || agreeing[i] != agreeing[i - 1]) uniq++;
                    if (uniq >= 2) ++confirmed;
                }
                confSum += conf;
                ++covered;
            }
            if (covered == 0) return false;
            double meanConf = confSum / covered;
            if (meanConf < prm.meanConfMin) return false;
            if ((double)(bestP - covered) / bestP > prm.maxUncovered) return false;
            if ((double)garbage / covered > prm.maxGarbage) return false;
            if (confirmed < prm.minConfirmed || 3 * confirmed < bestP) return false;
            string cyc = new string(cycle);
            string text = rotateForDisplay(cyc, c);
            bool sense = false;
            foreach (var w in cyclicTokens(cyc))
            {
                if (w.IndexOf('_') >= 0) continue;
                if (looksLikeCall(w) || w == "RRR" || w == "73"
                    || (w.Length == 2 && w[0] >= '2' && w[0] <= '5' && w[1] >= '6' && w[1] <= '9')
                    || (w.Length == 3 && w[0] == 'R' && w[1] >= '2' && w[1] <= '5' && w[2] >= '6' && w[2] <= '9'))
                    sense = true;
            }
            if (!sense) return false;
            int a0 = -1, z0 = -1;
            for (int i = 0; i < text.Length; i++) if (text[i] != ' ') { a0 = i; break; }
            for (int i = text.Length - 1; i >= 0; i--) if (text[i] != ' ') { z0 = i; break; }
            if (a0 < 0 || z0 - a0 + 1 < 3) return false;
            @out = new Result();
            @out.text = text.Substring(a0, z0 - a0 + 1);
            @out.fragments = bestUsed;
            @out.period = bestP;
            @out.meanConf = meanConf;
            double wsum = 0, dfsum = 0;
            @out.db = -99;
            foreach (int f in bestUsedIdx)
            {
                double w = group[f].weight * group[f].weight;
                wsum += w;
                dfsum += w * group[f].df;
                @out.ms += group[f].ms;
                @out.db = Math.Max(@out.db, group[f].db);
            }
            @out.df = wsum > 0 ? dfsum / wsum : group[0].df;
            @out.t = group[0].t;
            @out.f0 = group[0].f0;
            return true;
        }

        // tutti i pezzi del periodo: gruppi per DF, una riga per gruppo che aggiunge parole nuove
        public static List<Result> accumulate(List<Fragment> frags, Constraint c, List<string> shown)
        {
            var prm = new Params();
            var @out = new List<Result>();
            var sorted = new List<Fragment>();
            foreach (var f in frags) if (f.probs.Count > 0) sorted.Add(f);
            StableSort(sorted, (a, b) => a.df < b.df ? -1 : 0);
            var groups = new List<List<Fragment>>();
            foreach (var f in sorted)
                if (groups.Count == 0 || Math.Abs(f.df - groups[groups.Count - 1][0].df) > prm.dfTol) groups.Add(new List<Fragment> { f });
                else groups[groups.Count - 1].Add(f);
            foreach (var g in groups)
            {
                if (!accumulateGroup(g, c, prm, out Result r)) continue;
                bool news = false;
                foreach (var w in tokens(r.text))
                {
                    if (w.Length < 2 || w.IndexOf('_') >= 0) continue;
                    bool seen = false;
                    foreach (var s in shown) if (s.IndexOf(w, StringComparison.Ordinal) >= 0) { seen = true; break; }
                    if (!seen) { news = true; break; }
                }
                if (news) @out.Add(r);
            }
            return @out;
        }
    }
}
