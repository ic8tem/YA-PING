// YA-PING - porting in C# di decoderms.cpp e decoderpom.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con
// le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Funzioni di servizio usate da ISCAT e JT6M: copie private (pctile, ssort, db, f2a, testo dei messaggi).
using System;
using System.Globalization;
using System.Numerics;

namespace YAPING.Dsp.IscatJt6m
{
    internal static class MsPom
    {
        public const double DEC_SAMPLE_RATE = 11025.0;
        public static readonly double twopi = 8.0 * Math.Atan(1.0);

        // PomAll::db
        public static double db(double x)
        {
            double d = -99.0;
            if (x > 1.259e-10)
            {
                if (x < 0.000001) x = 0.000001;
                d = 10.0 * Math.Log10(x);
            }
            return d;
        }

        // PomAll::ps_hv
        public static double ps_hv(Complex z) => z.Real * z.Real + z.Imaginary * z.Imaginary;

        // 1/z come __divdc3 di libgcc (formula di Smith), usato per z=1.0/dz
        public static Complex Inv(Complex z)
        {
            double c = z.Real, d = z.Imaginary;
            if (Math.Abs(c) < Math.Abs(d))
            {
                double ratio = c / d, denom = (c * ratio) + d;
                return new Complex(ratio / denom, -1.0 / denom);
            }
            else
            {
                double ratio = d / c, denom = (d * ratio) + c;
                return new Complex(1.0 / denom, -ratio / denom);
            }
        }

        // DecoderMs::ssort solo con kflag=1, cosi' com'e' in MSHV: j=nn, quindi ordina anche x[nn] (un elemento oltre)
        public static void ssort(double[] x, int n)
        {
            double r, t, tt;
            int i, ij, j, k, l, m, nn;
            int[] il = new int[21], iu = new int[21];
            nn = n;
            if (nn < 1) return;
            m = 1; i = 0; j = nn; r = 0.375e0;
        c20:
            if (i == j) goto c60;
            if (r <= 0.5898437e0) r = r + 3.90625e-2;
            else r = r - 0.21875e0;
        c30:
            k = i;
            ij = i + (int)((j - i) * r);
            t = x[ij];
            if (x[i] > t) { x[ij] = x[i]; x[i] = t; t = x[ij]; }
            l = j;
            if (x[j] < t)
            {
                x[ij] = x[j]; x[j] = t; t = x[ij];
                if (x[i] > t) { x[ij] = x[i]; x[i] = t; t = x[ij]; }
            }
        c40:
            l = l - 1;
            if (x[l] > t) goto c40;
        c50:
            k = k + 1;
            if (x[k] < t) goto c50;
            if (k <= l) { tt = x[l]; x[l] = x[k]; x[k] = tt; goto c40; }
            if (l - i > j - k) { il[m] = i; iu[m] = l; i = k; m = m + 1; }
            else { il[m] = k; iu[m] = j; j = l; m = m + 1; }
            goto c70;
        c60:
            m = m - 1;
            if (m == 0) return;
            i = il[m]; j = iu[m];
        c70:
            if (j - i >= 1) goto c30;
            if (i == 1) goto c20;
            i = i - 1;
        c80:
            i = i + 1;
            if (i == j) goto c60;
            t = x[i + 1];
            if (x[i] <= t) goto c80;
            k = i;
        c90:
            x[k + 1] = x[k];
            k = k - 1;
            if (t < x[k]) goto c90;
            x[k + 1] = t;
            goto c80;
        }

        // DecoderMs::pctile: tmp deve avere almeno nmax+1 elementi (ssort legge tmp[nmax])
        public static double pctile(double[] x, int begin_x, double[] tmp, int nmax, double npct)
        {
            for (int i = 0; i < nmax; i++) tmp[i] = x[i + begin_x];
            ssort(tmp, nmax);
            int j = (int)((double)nmax * 0.01 * npct);
            if (j < 0) j = 0;
            if (j > nmax - 1) j = nmax - 1;
            return tmp[j];
        }

        // ---- adattatori di F2a (FFTW, segno -1 avanti, senza normalizzare) ----

        // four2a_d2c(a,d,nfft,-1,0): r2c di d[0..nfft-1]; in a si copiano solo nfft/2 valori
        public static void four2a_r2c(Complex[] a, double[] d, int nfft)
        {
            Complex[] r = Fft.RealForward(d, nfft);
            Array.Copy(r, a, nfft / 2);
        }

        // four2a_d2c(a,d,nfft,1,-1): c2r di a[0..nfft/2] in d[0..nfft-1]
        public static void four2a_c2r(Complex[] a, double[] d, int nfft)
        {
            double[] r = Fft.RealBackward(a, nfft);
            Array.Copy(r, d, nfft);
        }

        // four2a_c2c(a,nfft,isign,1): sul posto
        public static void four2a_c2c(Complex[] a, int nfft, int isign) => Fft.Complex(a, nfft, isign);

        // ---- testo (QString di Qt) ----

        public static string Mid(string s, int pos, int n)
        {
            if (pos < 0) { n += pos; pos = 0; }
            if (pos >= s.Length || n <= 0) return "";
            if (n > s.Length - pos) n = s.Length - pos;
            return s.Substring(pos, n);
        }

        public static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

        // QString("%1").arg(v,0,'f',p)
        public static string F(double v, int p)
        {
            if (double.IsNaN(v)) return "nan";
            if (double.IsInfinity(v)) return v > 0 ? "inf" : "-inf";
            return v.ToString("F" + p, CultureInfo.InvariantCulture);
        }

        // (int) di C++ da double (x86: fuori scala -> INT_MIN)
        public static int Ti(double v)
        {
            if (double.IsNaN(v) || v >= 2147483648.0 || v <= -2147483649.0) return int.MinValue;
            return (int)v;
        }

        public static string FormatFoldMsg(string str)
        {
            string s = "";
            int beg, end;
            for (beg = 0; beg < str.Length; beg++) if (str[beg] == ' ') break;
            for (end = str.Length - 1; end >= 0; end--) if (str[end] == ' ') break;
            if (beg == 0 || end == str.Length - 1 || beg == str.Length) s = str;
            else
            {
                s += Mid(str, end + 1, str.Length - (end + 1));
                s += Mid(str, 0, beg);
                s += Mid(str, beg, end - beg + 1);
            }
            return s;
        }

        public static string AlignMsgSpecWord(string msg, string word, ref bool f_align)
        {
            string s = "";
            int beg = 0;
            bool f_start_str = false;
            for (int i = 0; i < msg.Length; i++)
            {
                if (msg[i] != ' ' && !f_start_str) { f_start_str = true; beg = i; }
                if (f_start_str)
                {
                    if (msg[i] == ' ' || i == msg.Length - 1)
                    {
                        int end;
                        if (i == msg.Length - 1 && msg[i] != ' ') end = i + 1;
                        else end = i;
                        if (Mid(msg, beg, end - beg) == word)
                        {
                            s = " " + s;
                            s = Mid(msg, beg, msg.Length - beg) + s;
                            f_align = true;
                            return s;
                        }
                        else
                        {
                            f_start_str = false;
                            s += Mid(msg, beg, end - beg);
                            s += " ";
                        }
                    }
                }
            }
            return s;
        }

        // QString::trimmed
        public static string RemBegEndWSpaces(string str) => str.Trim(' ', '\t', '\n', '\v', '\f', '\r');

        public static string RemWSpacesInside(string s)
        {
            for (int i = 0; i < s.Length; i++) s = s.Replace("  ", " ");
            return s;
        }

        public static string FormatLongMsg(string msg, int max_count_msg)
        {
            int part = max_count_msg;
            msg = RemWSpacesInside(msg);
            msg = RemBegEndWSpaces(msg);
            while (msg.Length > part)
            {
                int pouse = msg.LastIndexOf(' ', part);
                int pouse_n = msg.LastIndexOf('\n', part);
                if (pouse <= pouse_n) pouse = -1;
                if (pouse == -1)
                {
                    pouse = part;
                    msg = msg.Insert(pouse, "\n");
                    part = (pouse + 1) + max_count_msg;
                }
                else
                {
                    msg = msg.Substring(0, pouse) + "\n" + msg.Substring(pouse + 1);
                    part = (pouse + 0) + max_count_msg;
                }
            }
            return msg;
        }
    }
}
