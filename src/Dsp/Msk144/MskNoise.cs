// YA-PING - porting in C# di hvmsknoise.h di MSHV-IC8TEM (strumenti anti-disturbo del decoder MSK144), dalla copia
// in NBMODES-IC8TEM. Il blanker a predizione lineare (2) e' un port di alt_noise_blanking() del firmware UHSDR (mcHF)
// di Michael Wild DL2FW (GPLv3); il blanker d'impulsi (1) segue l'idea del NB2 di WDSP (Warren Pratt NR0V).
// Licenza GNU GPL v3 o successiva.
//  1) blanker d'impulsi sul segnale analitico (modo 1 azzera, modo 3 limita conservando la fase)
//  2) blanker a predizione lineare sull'audio (modo 2)
//  3) ZAP: notch delle portanti fisse (righe strette costanti nel tempo)
using System;
using System.Numerics;

namespace YAPING.Dsp.Msk144
{
    internal static class MskNoise
    {
        const double PI_ = 3.14159265358979323846;

        // m-esimo elemento in ordine (come std::nth_element, che riordina v)
        static double Median(double[] v, int n)
        {
            if (n <= 0) return 0.0;
            Array.Sort(v, 0, n);
            return v[n / 2];
        }

        // ---------------------------------------------------------------- 1) blanker d'impulsi
        public static int BlankImpulses(Complex[] iq, int n, double fs = 12000.0, double kthr = 5.0, bool limit = false)
        {
            int BL = (int)(0.004 * fs), GAP = (int)(0.001 * fs), DMAX = (int)(0.003 * fs), BMAX = (int)(0.015 * fs);
            int GUARD = (int)(0.0005 * fs), SLEW = (int)(0.0005 * fs), SIDE = (int)(0.004 * fs);
            if (BL < 4 || n < BL * 12) return 0;

            double[] env = new double[n];
            for (int i = 0; i < n; ++i) env[i] = Math.Sqrt(iq[i].Real * iq[i].Real + iq[i].Imaginary * iq[i].Imaginary);
            int nb = n / BL;
            double[] bmed = new double[nb], refl = new double[nb], tmp = new double[Math.Max(SIDE + BL, 16)];
            for (int b = 0; b < nb; ++b)
            {
                Array.Copy(env, b * BL, tmp, 0, BL);
                bmed[b] = Median(tmp, BL);
            }
            for (int b = 0; b < nb; ++b)
            {
                int a = Math.Max(0, b - 4), z = Math.Min(nb - 1, b + 4);
                Array.Copy(bmed, a, tmp, 0, z - a + 1);
                refl[b] = Median(tmp, z - a + 1);
            }
            int nev = 0, i0 = 0;
            while (i0 < n)
            {
                int b = Math.Min(i0 / BL, nb - 1);
                if (!(refl[b] > 0.0 && env[i0] > kthr * refl[b])) { ++i0; continue; }
                int s = i0, e = i0;
                double peak = env[i0];
                for (int j = i0 + 1; j < n && j - e <= GAP; ++j)
                {
                    int bj = Math.Min(j / BL, nb - 1);
                    if (env[j] > kthr * refl[bj])
                    {
                        e = j;
                        if (env[j] > peak) peak = env[j];
                    }
                }
                i0 = e + 1;
                int c0 = s, c1 = e;
                while (c0 < e && env[c0] < 0.25 * peak) ++c0;
                while (c1 > s && env[c1] < 0.25 * peak) --c1;
                if (c1 - c0 + 1 > DMAX || e - s + 1 > BMAX) continue;   // un ping o un disturbo lungo: si lascia

                int cnt = 0;
                for (int k = Math.Max(0, s - GAP - SIDE); k < Math.Max(0, s - GAP); ++k) tmp[cnt++] = env[k];
                double lv = Median(tmp, cnt);
                cnt = 0;
                for (int k = Math.Min(n, e + GAP + 1); k < Math.Min(n, e + GAP + 1 + SIDE); ++k) tmp[cnt++] = env[k];
                double rv = Median(tmp, cnt);
                double side = Math.Max(lv, rv);
                if (side <= 0.0 || peak < kthr * side) continue;

                int a0 = s - GUARD, z0 = e + GUARD;
                if (limit)
                {
                    for (int idx = Math.Max(0, a0); idx <= Math.Min(n - 1, z0); ++idx)
                    {
                        double lim = 1.5 * refl[Math.Min(idx / BL, nb - 1)];
                        if (env[idx] > lim && env[idx] > 0.0)
                        {
                            double g = lim / env[idx];
                            iq[idx] = new Complex(iq[idx].Real * g, iq[idx].Imaginary * g);
                        }
                    }
                    ++nev;
                    continue;
                }
                for (int k = 0; k < SLEW; ++k)
                {
                    int idx = a0 - SLEW + k;
                    if (idx < 0 || idx >= n) continue;
                    double w = 0.5 + 0.5 * Math.Cos(PI_ * (k + 1) / (SLEW + 1));
                    iq[idx] = new Complex(iq[idx].Real * w, iq[idx].Imaginary * w);
                }
                for (int idx = Math.Max(0, a0); idx <= Math.Min(n - 1, z0); ++idx) iq[idx] = Complex.Zero;
                for (int k = 0; k < SLEW; ++k)
                {
                    int idx = z0 + 1 + k;
                    if (idx < 0 || idx >= n) continue;
                    double w = 0.5 - 0.5 * Math.Cos(PI_ * (k + 1) / (SLEW + 1));
                    iq[idx] = new Complex(iq[idx].Real * w, iq[idx].Imaginary * w);
                }
                ++nev;
            }
            return nev;
        }

        // ---------------------------------------------------------------- 2) blanker a predizione lineare (DL2FW)
        public static int LpcBlank(double[] x, int n, double kthr = 10.0)
        {
            const int ORD = 10, FR = 128, PL = 5, IL = 2 * PL + 1, MAXIMP = 5;
            if (n < 2 * FR) return 0;
            double[] e = new double[FR + ORD], m = new double[FR], tmp = new double[FR];
            double[] R = new double[ORD + 1], a = new double[ORD + 1], any = new double[ORD + 1];
            double[] fw = new double[ORD + IL], bw = new double[IL + ORD];
            int nimp = 0;
            for (int s = 0; s + FR <= n; s += FR)
            {
                for (int l = 0; l <= ORD; ++l)
                {
                    double acc = 0.0;
                    for (int t = 0; t < FR - l; ++t) acc += x[s + t] * x[s + t + l];
                    R[l] = acc;
                }
                if (!(R[0] > 0.0)) continue;
                R[0] *= (1.0 + 1.0e-9);
                a[0] = 1.0;
                for (int k = 1; k <= ORD; ++k) a[k] = 0.0;
                double alfa = R[0];
                bool ok = true;
                for (int mm = 1; mm <= ORD; ++mm)
                {
                    double sum = 0.0;
                    for (int u = 1; u < mm; ++u) sum += a[u] * R[mm - u];
                    double k = -(R[mm] + sum) / alfa;
                    for (int v = 1; v < mm; ++v) any[v] = a[v] + k * a[mm - v];
                    for (int w = 1; w < mm; ++w) a[w] = any[w];
                    a[mm] = k;
                    alfa *= (1.0 - k * k);
                    if (!(alfa > 0.0)) { ok = false; break; }
                }
                if (!ok) continue;

                for (int t = -ORD; t < FR; ++t)
                {
                    double acc = 0.0;
                    for (int j = 0; j <= ORD; ++j)
                    {
                        int idx = s + t - j;
                        if (idx >= 0 && idx < n) acc += a[j] * x[idx];
                    }
                    e[t + ORD] = acc;
                }
                for (int t = 0; t < FR; ++t)
                {
                    double acc = 0.0;
                    for (int j = 0; j <= ORD; ++j)
                    {
                        int ti = t - j;
                        if (ti >= -ORD) acc += a[ORD - j] * e[ti + ORD];
                    }
                    m[t] = acc;
                }
                Array.Copy(m, tmp, FR);
                double med = Median(tmp, FR);
                for (int t = 0; t < FR; ++t) tmp[t] = Math.Abs(m[t] - med);
                double sig = 1.4826 * Median(tmp, FR);
                if (!(sig > 0.0)) continue;
                double thr = kthr * sig;

                int cnt = 0;
                for (int t = ORD; t < FR && cnt < MAXIMP; ++t)
                {
                    if (Math.Abs(m[t] - med) <= thr) continue;
                    int r0 = t, r1 = t;
                    while (r0 > 0 && Math.Abs(m[r0 - 1] - med) > 0.5 * thr) --r0;
                    while (r1 < FR - 1 && Math.Abs(m[r1 + 1] - med) > 0.5 * thr) ++r1;
                    if (r1 - r0 + 1 > IL) { t = r1; continue; }
                    int c = s + t - ORD;
                    int first = c - PL, last = c + PL;
                    if (first - ORD < 0 || last + ORD >= n) { t += PL; continue; }
                    for (int k = 0; k < ORD; ++k) fw[k] = x[first - ORD + k];
                    for (int q = 0; q < IL; ++q)
                    {
                        double acc = 0.0;
                        for (int j = 1; j <= ORD; ++j) acc -= a[j] * fw[ORD + q - j];
                        fw[ORD + q] = acc;
                    }
                    for (int k = 0; k < ORD; ++k) bw[IL + k] = x[last + 1 + k];
                    for (int q = IL - 1; q >= 0; --q)
                    {
                        double acc = 0.0;
                        for (int j = 1; j <= ORD; ++j) acc -= a[j] * bw[q + j];
                        bw[q] = acc;
                    }
                    for (int q = 0; q < IL; ++q)
                    {
                        double wb = (double)q / (double)(IL - 1);
                        x[first + q] = (1.0 - wb) * fw[ORD + q] + wb * bw[q];
                    }
                    ++cnt;
                    ++nimp;
                    t += PL;
                }
            }
            return nimp;
        }

        // ---------------------------------------------------------------- 3) ZAP delle portanti
        // FFT radice 2 sul posto, avanti (la stessa di MSHV-IC8TEM, per avere gli stessi numeri)
        static void Fft(double[] a, int n)
        {
            for (int i = 1, j = 0; i < n; ++i)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double t = a[2 * i]; a[2 * i] = a[2 * j]; a[2 * j] = t;
                    t = a[2 * i + 1]; a[2 * i + 1] = a[2 * j + 1]; a[2 * j + 1] = t;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * PI_ / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1.0, ci = 0.0;
                    for (int k = 0; k < len / 2; ++k)
                    {
                        int p = i + k, q = i + k + len / 2;
                        double tr = a[2 * q] * cr - a[2 * q + 1] * ci;
                        double ti = a[2 * q] * ci + a[2 * q + 1] * cr;
                        a[2 * q] = a[2 * p] - tr;
                        a[2 * q + 1] = a[2 * p + 1] - ti;
                        a[2 * p] += tr;
                        a[2 * p + 1] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }

        const int ZAP_N = 2048, ZAP_MAXL = 8;
        const double ZAP_TONE = 12.0;

        static int ZapSlices(double[] x, int n, double fs, out double[] outp, out double[] tone, out int kb0, out int nbin)
        {
            kb0 = (int)(300.0 * ZAP_N / fs);
            int kb1 = (int)(2700.0 * ZAP_N / fs);
            nbin = kb1 - kb0 + 1;
            int ns = n / ZAP_N;
            outp = new double[ns * nbin];
            tone = new double[ns];
            double[] a = new double[2 * ZAP_N], tmp = new double[nbin];
            int q0 = (int)(1000.0 * ZAP_N / fs), q1 = (int)(5000.0 * ZAP_N / fs);
            double[] sq = new double[q1 - q0 + 1], sqc = new double[q1 - q0 + 1];
            for (int s = 0; s < ns; ++s)
            {
                for (int t = 0; t < ZAP_N; ++t)
                {
                    double w = 0.5 - 0.5 * Math.Cos(2.0 * PI_ * t / ZAP_N);
                    double v = x[s * ZAP_N + t];
                    a[2 * t] = w * v * v;
                    a[2 * t + 1] = 0.0;
                }
                Fft(a, ZAP_N);
                for (int k = q0; k <= q1; ++k) sq[k - q0] = a[2 * k] * a[2 * k] + a[2 * k + 1] * a[2 * k + 1];
                Array.Copy(sq, sqc, sq.Length);
                double sqm = Median(sqc, sqc.Length);
                double p2 = 0.0, p4 = 0.0;
                int k2 = -1, k4 = -1;
                for (int k = q0; k <= q1; ++k)
                {
                    double f = k * fs / ZAP_N;
                    double v = sq[k - q0];
                    if (Math.Abs(f - 2000.0) <= 420.0 && v > p2) { p2 = v; k2 = k; }
                    if (Math.Abs(f - 4000.0) <= 420.0 && v > p4) { p4 = v; k4 = k; }
                }
                double dsep = (k2 >= 0 && k4 >= 0) ? Math.Abs((k4 - k2) * fs / ZAP_N - 2000.0) : 1.0e9;
                tone[s] = (sqm > 0.0 && dsep <= 18.0) ? Math.Min(p2, p4) / sqm : 0.0;

                for (int t = 0; t < ZAP_N; ++t)
                {
                    double w = 0.5 - 0.5 * Math.Cos(2.0 * PI_ * t / ZAP_N);
                    a[2 * t] = w * x[s * ZAP_N + t];
                    a[2 * t + 1] = 0.0;
                }
                Fft(a, ZAP_N);
                int o = s * nbin;
                for (int k = 0; k < nbin; ++k)
                {
                    double re = a[2 * (kb0 + k)], im = a[2 * (kb0 + k) + 1];
                    outp[o + k] = re * re + im * im;
                }
                Array.Copy(outp, o, tmp, 0, nbin);
                double med = Median(tmp, nbin);
                if (med > 0.0) for (int k = 0; k < nbin; ++k) outp[o + k] /= med;
            }
            return ns;
        }

        /// <summary>Tempo reale: spettri delle ultime 32 fette (circa 5,5 s), per riconoscere le portanti da un blocco all'altro.</summary>
        public sealed class ZapState
        {
            public const int Ring = 32;
            public double[] Spec, Tone;
            public int Nbin, Nsl, Pos;
        }

        /// <summary>Righe strette e costanti (Hz): del periodo intero, oppure (st) delle ultime fette in tempo reale.</summary>
        public static int ZapFindLines(double[] x, int n, double fs, double[] lines, ZapState st = null)
        {
            int ns = ZapSlices(x, n, fs, out double[] src, out double[] tones, out int kb0, out int nbin);
            int nsl = ns;
            if (st != null)
            {
                if (st.Nbin != nbin) { st.Nbin = nbin; st.Nsl = st.Pos = 0; st.Spec = new double[ZapState.Ring * nbin]; st.Tone = new double[ZapState.Ring]; }
                for (int s = 0; s < ns; ++s)
                {
                    Array.Copy(src, s * nbin, st.Spec, st.Pos * nbin, nbin);
                    st.Tone[st.Pos] = tones[s];
                    st.Pos = (st.Pos + 1) % ZapState.Ring;
                    if (st.Nsl < ZapState.Ring) st.Nsl++;
                }
                src = st.Spec; nsl = st.Nsl;
                tones = new double[nsl]; Array.Copy(st.Tone, tones, nsl);
            }
            if (nsl < 12 || nbin < 40) return 0;
            double[] tc = (double[])tones.Clone();
            if (Median(tc, tc.Length) > ZAP_TONE) return 0;   // segnale MSK quasi sempre presente: nessun notch

            double[] M = new double[nbin], col = new double[nsl], R = new double[nbin], tmp = new double[17];
            for (int k = 0; k < nbin; ++k)
            {
                for (int s = 0; s < nsl; ++s) col[s] = src[s * nbin + k];
                M[k] = Median(col, nsl);
            }
            for (int k = 0; k < nbin; ++k)
            {
                int a = Math.Max(0, k - 8), z = Math.Min(nbin - 1, k + 8);
                Array.Copy(M, a, tmp, 0, z - a + 1);
                R[k] = Median(tmp, z - a + 1);
            }
            double[] fl = new double[64], pw = new double[64];
            int nl = 0;
            for (int k = 1; k < nbin - 1 && nl < 64; ++k)
            {
                if (!(R[k] > 0.0) || M[k] <= 8.0 * R[k] || M[k] < M[k - 1] || M[k] < M[k + 1]) continue;
                if (k < 3 || k > nbin - 4 || M[k] < 4.0 * M[k - 3] || M[k] < 4.0 * M[k + 3]) continue;
                bool comb = false;
                double[] sp = { fs / 864.0, 50.0 };
                for (int q = 0; q < 2 && !comb; ++q)
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        double kk = k + sg * sp[q] * ZAP_N / fs;
                        int k0 = (int)Math.Floor(kk);
                        if (k0 < 0 || k0 + 1 >= nbin) continue;
                        double fr = kk - k0;
                        double v = (1.0 - fr) * M[k0] + fr * M[k0 + 1];
                        if (v > 3.0 * R[k]) comb = true;
                    }
                if (comb) continue;
                double den = M[k - 1] - 2.0 * M[k] + M[k + 1];
                double d = (den != 0.0) ? 0.5 * (M[k - 1] - M[k + 1]) / den : 0.0;
                if (d > 0.5) d = 0.5;
                if (d < -0.5) d = -0.5;
                fl[nl] = (kb0 + k + d) * fs / ZAP_N;
                pw[nl] = M[k] / R[k];
                ++nl;
            }
            if (nl == 0) return 0;
            int npair = 0;
            for (int p = 0; p < nl; ++p)
                for (int q = p + 1; q < nl; ++q)
                {
                    double dlt = Math.Abs(fl[q] - fl[p]);
                    if (dlt > 600.0) continue;
                    double r50 = Math.Abs(dlt - 50.0 * Math.Floor(dlt / 50.0 + 0.5));
                    double r14 = Math.Abs(dlt - (12000.0 / 864.0) * Math.Floor(dlt / (12000.0 / 864.0) + 0.5));
                    if (r50 < 1.5 || r14 < 1.0) ++npair;
                }
            if (npair >= 2 || nl > ZAP_MAXL) return 0;
            for (int p = 0; p < nl; ++p)
                for (int q = p + 1; q < nl; ++q)
                    if (pw[q] > pw[p])
                    {
                        double t = pw[p]; pw[p] = pw[q]; pw[q] = t;
                        t = fl[p]; fl[p] = fl[q]; fl[q] = t;
                    }
            for (int p = 0; p < nl; ++p) lines[p] = fl[p];
            return nl;
        }

        /// <summary>Notch di 10 Hz per riga sullo spettro (bin positivi).</summary>
        public static void ZapApply(Complex[] spec, int nfft, double fs, double[] lines, int nl, double halfw = 5.0)
        {
            double df = fs / nfft;
            int nh = nfft / 2;
            for (int l = 0; l < nl; ++l)
            {
                int ia = (int)Math.Floor((lines[l] - halfw) / df);
                int ib = (int)Math.Ceiling((lines[l] + halfw) / df);
                if (ia < 1) ia = 1;
                if (ib > nh) ib = nh;
                for (int k = ia; k <= ib; ++k) spec[k] = Complex.Zero;
            }
        }
    }
}
