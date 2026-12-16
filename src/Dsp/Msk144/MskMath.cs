// YA-PING - funzioni di appoggio del porting del decoder MSK144 di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia
// con le modifiche IC8TEM in NBMODES-IC8TEM (decoderpom.cpp: indexx_msk, maxloc, cshift1; decoderms.cpp: tweak1;
// adattatore four2a_c2c sopra Fft.cs). Licenza GNU GPL v3 o successiva.
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace YAPING.Dsp.Msk144
{
    internal static class MskMath
    {
        // ---- cabs() del C: hypot della libm (stessi numeri di MSHV su Linux), altrimenti radice
        [DllImport("libm.so.6", EntryPoint = "hypot")] static extern double libm_hypot(double x, double y);
        static readonly bool haveLibm = ProbeLibm();
        static bool ProbeLibm()
        {
            try { return RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && libm_hypot(3.0, 4.0) == 5.0; }
            catch { return false; }
        }
        public static double Cabs(Complex z) => haveLibm ? libm_hypot(z.Real, z.Imaginary) : Math.Sqrt(z.Real * z.Real + z.Imaginary * z.Imaginary);

        // ---- divisione complessa come __divdc3 della libgcc (algoritmo di Smith)
        public static Complex CDiv(Complex num, Complex den)
        {
            double a = num.Real, b = num.Imaginary, c = den.Real, d = den.Imaginary, ratio, denom, x, y;
            if (Math.Abs(c) < Math.Abs(d))
            {
                ratio = c / d; denom = (c * ratio) + d;
                x = ((a * ratio) + b) / denom; y = ((b * ratio) - a) / denom;
            }
            else
            {
                ratio = d / c; denom = (d * ratio) + c;
                x = ((b * ratio) + a) / denom; y = (b - (a * ratio)) / denom;
            }
            return new Complex(x, y);
        }

        public static Complex Mul(Complex p, Complex q) => new Complex(p.Real * q.Real - p.Imaginary * q.Imaginary, p.Real * q.Imaginary + p.Imaginary * q.Real);
        public static Complex MulConj(Complex p, Complex q) => new Complex(p.Real * q.Real + p.Imaginary * q.Imaginary, p.Imaginary * q.Real - p.Real * q.Imaginary);
        public static Complex Scale(Complex p, double s) => new Complex(p.Real * s, p.Imaginary * s);

        // ---- four2a_c2c di MSHV (FFTW): isign -1 avanti, +1 indietro, senza normalizzare
        public static void four2a_c2c(Complex[] a, int nfft, int isign) => FftPlan.Get(nfft).Transform(a, isign);

        // ---- tweak1: sposta la frequenza di f0 Hz
        public static void tweak1(Complex[] ca, int jz, double f0, Complex[] cb, double sampleRate)
        {
            double twopi = 8.0 * Math.Atan(1.0);
            Complex w = new Complex(1.0, 1.0);
            double dphi = twopi * f0 / sampleRate;
            Complex wstep = new Complex(Math.Cos(dphi), Math.Sin(dphi));
            for (int i = 0; i < jz; i++)
            {
                w = Mul(w, wstep);
                cb[i] = Mul(w, ca[i]);
            }
        }

        public static void cshift1(Complex[] a, int cou_a, int ish, Complex[] t)
        {
            Array.Copy(a, t, cou_a);
            if (ish > 0)
                for (int i = 0; i < cou_a; i++) a[i] = i + ish < cou_a ? t[i + ish] : t[i + ish - cou_a];
            if (ish < 0)
                for (int i = 0; i < cou_a; i++) a[i] = i + ish < 0 ? t[i + ish + cou_a] : t[i + ish];
        }

        public static int maxloc_da_beg_to_end(double[] a, int a_beg, int a_end, int off = 0)
        {
            double max = a[a_beg + off];
            int loc = a_beg;
            for (int i = a_beg; i < a_end; ++i) if (a[i + off] > max) { loc = i; max = a[i + off]; }
            return loc;
        }
        public static int maxloc_da_end_to_beg(double[] a, int a_beg, int a_end)
        {
            double max = a[a_end - 1];
            int loc = a_end - 1;
            for (int i = a_end - 1; i >= a_beg; --i) if (a[i] > max) { loc = i; max = a[i]; }
            return loc;
        }
        public static int maxloc_absdca_beg_to_end(Complex[] a, int a_beg, int a_end)
        {
            double max = Cabs(a[a_beg]);
            int loc = a_beg;
            for (int i = a_beg; i < a_end; i++)
            {
                double v = Cabs(a[i]);
                if (v > max) { loc = i; max = v; }
            }
            return loc;
        }
        public static Complex sum_dca_mplay_conj_dca(Complex[] a, int a_beg, int a_end, Complex[] b)
        {
            Complex sum = Complex.Zero;
            int b_c = 0;
            for (int i = a_beg; i < a_end; i++) sum += MulConj(a[i], b[b_c++]);
            return sum;
        }

        /// <summary>indexx_msk di MSHV (Numerical Recipes): indici 0..n compreso, ordine crescente di arr[off+i].</summary>
        public static void indexx_msk(double[] arr0, int off, int n, int[] indx)
        {
            const int M = 7, NSTACK = 50;
            int i, indxt, ir, itemp, j, jstack, k, l;
            int[] istack = new int[NSTACK + 50];
            double a;
            Func<int, double> arr = q => arr0[off + q];
            for (j = 0; j <= n; j++) indx[j] = j;
            jstack = -1;
            l = 0;
            ir = n;
        c1:
            if (ir - l < M)
            {
                for (j = l + 1; j <= ir; j++)
                {
                    indxt = indx[j];
                    a = arr(indxt);
                    for (i = j - 1; i >= 0; i--)
                    {
                        if (arr(indx[i]) <= a) goto c2;
                        indx[i + 1] = indx[i];
                    }
                    i = -1;
                c2:
                    indx[i + 1] = indxt;
                }
                if (jstack < 1) return;
                ir = istack[jstack];
                l = istack[jstack - 1];
                jstack = jstack - 2;
            }
            else
            {
                k = (l + ir) / 2;
                itemp = indx[k]; indx[k] = indx[l + 1]; indx[l + 1] = itemp;
                if (arr(indx[l + 1]) > arr(indx[ir])) { itemp = indx[l + 1]; indx[l + 1] = indx[ir]; indx[ir] = itemp; }
                if (arr(indx[l]) > arr(indx[ir])) { itemp = indx[l]; indx[l] = indx[ir]; indx[ir] = itemp; }
                if (arr(indx[l + 1]) > arr(indx[l])) { itemp = indx[l + 1]; indx[l + 1] = indx[l]; indx[l] = itemp; }
                i = l + 1;
                j = ir;
                indxt = indx[l];
                a = arr(indxt);
            c3:
                i = i + 1;
                if (arr(indx[i]) < a) goto c3;
            c4:
                j = j - 1;
                if (j < 0) j = 0;
                if (arr(indx[j]) > a) goto c4;
                if (j < i) goto c5;
                itemp = indx[i]; indx[i] = indx[j]; indx[j] = itemp;
                goto c3;
            c5:
                indx[l] = indx[j];
                indx[j] = indxt;
                jstack = jstack + 2;
                if (jstack > NSTACK) return;
                if (ir - i + 1 >= j - l)
                {
                    istack[jstack] = ir;
                    istack[jstack - 1] = i;
                    ir = j - 1;
                }
                else
                {
                    istack[jstack] = j - 1;
                    istack[jstack - 1] = l;
                    l = i;
                }
            }
            goto c1;
        }

        /// <summary>QString("%1").arg(v,0,'f',1)</summary>
        public static string F1(double v) => v.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
    }
}
