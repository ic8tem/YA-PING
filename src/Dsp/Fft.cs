// YA-PING - FFT complessa di qualsiasi lunghezza (radice mista 2, 3, 4, 5 e generica; Bluestein per i primi grandi).
// Stessa convenzione di FFTW: avanti (sign = -1) exp(-2 pi i jk/n), indietro (sign = +1) exp(+2 pi i jk/n), senza normalizzare.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Concurrent;
using System.Numerics;

namespace YAPING.Dsp
{
    public sealed class FftPlan
    {
        public readonly int N;
        readonly int[] factors;
        readonly Complex[] twF, twB;      // exp(-+2 pi i k/N)
        readonly FftPlan blue;            // Bluestein: piano di lunghezza potenza di 2
        readonly Complex[] chirpF, chirpB, chirpFftF, chirpFftB;
        [ThreadStatic] static Complex[] scratchT;

        static readonly ConcurrentDictionary<int, FftPlan> cache = new ConcurrentDictionary<int, FftPlan>();
        public static FftPlan Get(int n) => cache.GetOrAdd(n, k => new FftPlan(k));

        FftPlan(int n)
        {
            if (n < 1) throw new ArgumentException("n");
            N = n;
            var f = new System.Collections.Generic.List<int>();
            int m = n;
            foreach (int p in new[] { 4, 2, 3, 5, 7 }) while (m % p == 0) { f.Add(p); m /= p; }
            for (int p = 11; p * p <= m; p += 2) while (m % p == 0) { f.Add(p); m /= p; }
            if (m > 1) f.Add(m);
            int big = 0; foreach (int p in f) big = Math.Max(big, p);
            twF = new Complex[n]; twB = new Complex[n];
            for (int k = 0; k < n; k++)
            {
                double a = 2 * Math.PI * k / n;
                twF[k] = new Complex(Math.Cos(a), -Math.Sin(a));
                twB[k] = new Complex(Math.Cos(a), Math.Sin(a));
            }
            if (big > 64)
            {
                // Bluestein
                int L = 1; while (L < 2 * n - 1) L <<= 1;
                blue = Get(L);
                chirpF = new Complex[n]; chirpB = new Complex[n];
                for (int k = 0; k < n; k++)
                {
                    double a = Math.PI * ((long)k * k % (2L * n)) / n;
                    chirpF[k] = new Complex(Math.Cos(a), -Math.Sin(a));
                    chirpB[k] = new Complex(Math.Cos(a), Math.Sin(a));
                }
                chirpFftF = MakeChirpFft(chirpB, L); // per il segno avanti si convolve con exp(+i pi k^2/n)
                chirpFftB = MakeChirpFft(chirpF, L);
                factors = null;
            }
            else factors = f.ToArray();
        }

        Complex[] MakeChirpFft(Complex[] c, int L)
        {
            var b = new Complex[L];
            b[0] = c[0];
            for (int k = 1; k < N; k++) { b[k] = c[k]; b[L - k] = c[k]; }
            blue.Transform(b, -1);
            return b;
        }

        /// <summary>Trasformata sul posto. sign = -1 avanti, +1 indietro (senza 1/N).</summary>
        public void Transform(Complex[] x, int sign)
        {
            if (N == 1) return;
            if (factors == null) { Bluestein(x, sign); return; }
            Complex[] t = scratchT;
            if (t == null || t.Length < N) scratchT = t = new Complex[Math.Max(N, 16)];
            Recurse(x, 0, 1, t, 0, N, 0, sign < 0 ? twF : twB);
            Array.Copy(t, x, N);
        }

        // out[o..o+n) = DFT di in[i0 + s*j], j=0..n-1 ; fi = indice del fattore
        void Recurse(Complex[] input, int i0, int s, Complex[] output, int o, int n, int fi, Complex[] tw)
        {
            if (n == 1) { output[o] = input[i0]; return; }
            int p = factors[fi], m = n / p;
            for (int q = 0; q < p; q++) Recurse(input, i0 + q * s, s * p, output, o + q * m, m, fi + 1, tw);
            int step = N / n;  // tw[k*step] = exp(-+2 pi i k / n)
            if (p == 2)
            {
                for (int k = 0; k < m; k++)
                {
                    Complex a = output[o + k], b = output[o + m + k] * tw[k * step];
                    output[o + k] = a + b; output[o + m + k] = a - b;
                }
            }
            else if (p == 4)
            {
                bool fwd = ReferenceEquals(tw, twF);
                for (int k = 0; k < m; k++)
                {
                    Complex a0 = output[o + k];
                    Complex a1 = output[o + m + k] * tw[k * step];
                    Complex a2 = output[o + 2 * m + k] * tw[2 * k * step];
                    Complex a3 = output[o + 3 * m + k] * tw[3 * k * step];
                    Complex b0 = a0 + a2, b1 = a0 - a2, b2 = a1 + a3, b3 = a1 - a3;
                    // moltiplicazione per -i (avanti) o +i (indietro)
                    Complex b3r = fwd ? new Complex(b3.Imaginary, -b3.Real) : new Complex(-b3.Imaginary, b3.Real);
                    output[o + k] = b0 + b2;
                    output[o + m + k] = b1 + b3r;
                    output[o + 2 * m + k] = b0 - b2;
                    output[o + 3 * m + k] = b1 - b3r;
                }
            }
            else
            {
                Complex[] tmp = new Complex[p];
                int sp = N / p;
                for (int k = 0; k < m; k++)
                {
                    for (int q = 0; q < p; q++) tmp[q] = output[o + q * m + k] * tw[(q * k * step) % N];
                    for (int r = 0; r < p; r++)
                    {
                        Complex acc = Complex.Zero;
                        for (int q = 0; q < p; q++) acc += tmp[q] * tw[(q * r % p) * sp];
                        output[o + r * m + k] = acc;
                    }
                }
            }
        }

        void Bluestein(Complex[] x, int sign)
        {
            int L = blue.N;
            Complex[] ch = sign < 0 ? chirpF : chirpB;
            Complex[] cf = sign < 0 ? chirpFftF : chirpFftB;
            var a = new Complex[L];
            for (int k = 0; k < N; k++) a[k] = x[k] * ch[k];
            blue.Transform(a, -1);
            for (int k = 0; k < L; k++) a[k] *= cf[k];
            blue.Transform(a, +1);
            double inv = 1.0 / L;
            for (int k = 0; k < N; k++) x[k] = a[k] * ch[k] * inv;
        }
    }

    public static class Fft
    {
        /// <summary>Complessa sul posto: sign = -1 avanti, +1 indietro (come FFTW, senza normalizzare).</summary>
        public static void Complex(Complex[] x, int n, int sign)
        {
            var p = FftPlan.Get(n);
            if (x.Length == n) { p.Transform(x, sign); return; }
            var t = new Complex[n]; Array.Copy(x, t, n); p.Transform(t, sign); Array.Copy(t, x, n);
        }

        /// <summary>Da reale a complessa come fftw_plan_dft_r2c_1d: n/2+1 uscite, segno avanti.</summary>
        public static Complex[] RealForward(double[] x, int n)
        {
            var t = new Complex[n];
            for (int i = 0; i < n && i < x.Length; i++) t[i] = x[i];
            FftPlan.Get(n).Transform(t, -1);
            var r = new Complex[n / 2 + 1];
            Array.Copy(t, r, n / 2 + 1);
            return r;
        }

        /// <summary>Da complessa (n/2+1 valori, simmetria hermitiana) a reale come fftw_plan_dft_c2r_1d, senza normalizzare.</summary>
        public static double[] RealBackward(Complex[] c, int n)
        {
            var t = new Complex[n];
            for (int k = 0; k <= n / 2 && k < c.Length; k++) t[k] = c[k];
            for (int k = n / 2 + 1; k < n; k++) t[k] = System.Numerics.Complex.Conjugate(c[n - k]);
            FftPlan.Get(n).Transform(t, +1);
            var r = new double[n];
            for (int i = 0; i < n; i++) r[i] = t[i].Real;
            return r;
        }
    }
}
