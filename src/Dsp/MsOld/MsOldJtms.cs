// YA-PING - porting in C# di decoderjtms.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Decoder JTMS: setupms, msdf (DF), syncms (sincronismo dei caratteri), lenms (lunghezza del messaggio),
// decodems, foldms e jtms (righe come MSHV).
using System;
using System.Collections.Generic;
using System.Numerics;

namespace YAPING.Dsp.MsOld
{
    internal sealed partial class MsOldCore
    {
        // cc_JTMS_RX di config_msg_all.h
        static readonly char[] cc_JTMS_RX =
        {
            '0','1','2','3','4','5','6','7','8','9','A','B','C','D','E','F','G','H','I',
            'J','K','L','M','N','O','P','Q','R','S','T','U','V','W','X','Y','Z','.','/','?','-',
            ' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ',' ','_',' ',' ',' ',' ',' ','@'
        };

        double jtms_dfx;
        readonly Complex[] cwb_jtms = new Complex[56];
        readonly Complex[,] cw_jtms_ = new Complex[64, 56];
        const int JTMS_NZ = 65536;   // in MSHV 512*1024; nfft1 <= 44100 (al massimo 2 s)
        Complex[] jtms_cdat;
        double[] jtms_s;

        // forme d'onda dei 64 caratteri (6 bit + parita', 8 campioni per bit)
        void setupms()
        {
            int[] nb = new int[7];
            int nsps = 8;
            double dt = 1.0 / DEC_SAMPLE_RATE;
            double f0 = 1155.46875;
            double f1 = 1844.53125;
            double dphi0 = twopi * dt * f0;
            double dphi1 = twopi * dt * f1;
            for (int i = 0; i < 64; i++)
            {
                int k = 0;
                int m = 0;
                for (int n = 5; n >= 0; n--)
                {
                    nb[k] = 1 & (i >> n);
                    m = m + nb[k];
                    k++;
                }
                nb[k] = m & 1;
                k++;
                double phi = 0.0;
                int j = 0;
                for (int x = 0; x < 7; x++)
                {
                    double dphi = nb[x] == 0 ? dphi0 : dphi1;
                    for (int ii = 0; ii < nsps; ii++)
                    {
                        phi = phi + dphi;
                        cw_jtms_[i, j] = new Complex(Math.Cos(phi), Math.Sin(phi));
                        j++;
                    }
                }
            }
            for (int z = 0; z < 56; z++) cwb_jtms[z] = cw_jtms_[57, z];
        }

        static double dot_product_da_da(double[] a, double[] b, int size, int offset_b)
        {
            double sum = 0;
            for (int i = 0; i < size; i++) sum += a[i] * b[i + offset_b];
            return sum;
        }

        // passa-alto: toglie una media mobile tipo RC (costante nwidth)
        static void hipass(double[] y, int y_begin, int npts, int nwidth)
        {
            if (nwidth < 1) return;
            double c1 = 1.0 / nwidth;
            double c2 = 1.0 - c1;
            double s = 0.0;
            for (int i = 0; i < nwidth; i++) s = s + y[i + y_begin];
            double ave = c1 * s;
            for (int i = 0; i < npts; i++)
            {
                double y0 = y[i + y_begin];
                y[i + y_begin] = y0 - ave;
                ave = c1 * y0 + c2 * ave;
            }
        }

        // DF dallo spettro del segnale analitico al quadrato
        double msdf(Complex[] cdat, int npts, int t2, int nfft1, double f0, int nfreeze, int mousedf, int dftolerance)
        {
            double snrsq2;
            int nsps = 8;
            double @base;
            double df1 = DEC_SAMPLE_RATE / nfft1;
            int nh = nfft1 / 2;
            double fac = 1.0 / (nfft1 * nfft1);
            double[] sq = new double[Math.Max(32768, nh + 1)];
            Complex[] c = new Complex[Math.Max(32768 * 2 + 10, nfft1)];
            // ccf(-3202:3201) di MSHV; piu' largo con tolleranze oltre 400 Hz (in MSHV fuori dai limiti)
            int CO = Math.Max(3202, (int)(2.0 * Math.Max(400, dftolerance + Math.Abs(mousedf)) / df1) + 8);
            double[] ccf = new double[2 * CO + 2];

            for (int i = 0; i < npts; i++)
            {
                Complex q = cdat[i] * cdat[i];
                c[i] = new Complex(fac * q.Real, fac * q.Imaginary);
            }
            for (int i = npts; i < nfft1; i++) c[i] = Complex.Zero;
            f2a.four2a_c2c(c, nfft1, -1, 1);

            // spettro a frequenze doppie
            double fa = 2.0 * (f0 - 400.0);
            double fb = 2.0 * (f0 + 400.0);
            int j0 = (int)(2.0 * f0 / df1);
            int ja = (int)(fa / df1);
            int jb = (int)(fb / df1);
            int jd = (int)(nfft1 / nsps);
            for (int j = 0; j < nh + 0; j++) sq[j] = ps_hv(c[j]);
            for (int j = ja; j < jb; j++) ccf[CO + j - j0 - 0] = sq[j] + sq[j + jd];

            // tmp[jb-ja] e' un locale non inizializzato in MSHV: zero
            double[] tmp = new double[jb - ja + 1];
            @base = pctile(ccf, CO + (ja - j0 - 0), tmp, jb - ja + 0, 50.0);
            if (@base == 0.0) @base = 1.0;
            for (int j = -3201; j < 3201; j++) ccf[CO + j] = ccf[CO + j] / @base;

            if (nfreeze > 0)
            {
                fa = 2.0 * (f0 + mousedf - dftolerance);
                fb = 2.0 * (f0 + mousedf + dftolerance);
            }
            ja = (int)(fa / df1);
            jb = (int)(fb / df1);
            double smax = 0.0;
            int jpk = t2;
            for (int j = ja; j < jb; j++)
            {
                int k = j - j0 - 0;
                if (k + CO < 0 || k + CO >= ccf.Length) continue;
                if (ccf[CO + k] > smax)
                {
                    smax = ccf[CO + k];
                    jpk = j;
                }
            }
            double fpk = (jpk - 0) * df1;
            jtms_dfx = 0.5 * fpk - f0;
            snrsq2 = smax;
            return snrsq2;
        }

        // sincronismo dei caratteri: bonta' dell'aggancio a <spazio> e istogramma modulo 56
        int syncms(Complex[] cdat, int npts, Complex[] cwb, double[] r)
        {
            int[] hist = new int[56];
            double rlim;
            int jz = npts - 55;
            for (int j = 0; j < jz; j++)
            {
                Complex z = Complex.Zero;
                double ss = 0.0;
                for (int i = 0; i < 56; i++)
                {
                    ss = ss + cabs(cdat[i + j]);
                    z = z + cdat[i + j] * Complex.Conjugate(cwb[i]);
                }
                if (ss == 0.0) ss = 1.0;
                r[j] = cabs(z) / ss;
            }
            double ncut = 99.0 * (double)(jz - 10) / (double)(jz);
            double[] tmp = new double[Math.Max(jz, 0) + 1];   // tmp[jz] = 0 (locale nuovo)
            rlim = pctile(r, 0, tmp, jz, ncut);
            for (int j = 0; j < 56; j++) hist[j] = 0;
            for (int j = 0; j < jz; j++)
            {
                int k = j % 56;
                if (r[j] > rlim) hist[k] = hist[k] + 1;
            }
            int pos = 0;
            int s_max = -300000;
            for (int x = 0; x < 56; x++)
            {
                int max = hist[x];
                if (s_max < max)
                {
                    s_max = max;
                    pos = x;
                }
            }
            return pos;
        }

        // lunghezza del messaggio dall'autocorrelazione
        static int lenms(double[] r, int npts)
        {
            int msglen = 0;
            const int NMSGMAX = (37 + 9) * 56;
            double[] acf = new double[NMSGMAX];
            int[] np = { 5, 7, 9, 11, 13, 17, 19, 23, 29, 31, 33, 35, 37 };
            if (npts >= 8 * 56)
            {
                double sum = 0.0;
                for (int i = 0; i < npts; i++) sum += r[i];
                for (int i = 0; i < npts; i++) r[i] = r[i] - sum / npts;
                double acfmax = 0.0;
                double acf0 = dot_product_da_da(r, r, npts, 0);
                if (acf0 == 0.0) acf0 = 1.0;
                int kz = (int)Math.Min((int)(0.75 * npts), NMSGMAX);
                for (int k = 7; k < kz; k++)
                {
                    double fac = (float)npts / (float)(npts - k);   // in MSHV: float(npts)/(npts-k)
                    acf[k] = fac * dot_product_da_da(r, r, npts, k) / acf0;
                }
                hipass(acf, 7, kz - 7, 50);
                int kpk = 1;
                for (int k = 7; k < kz; k++)
                {
                    if (acf[k] > acfmax)
                    {
                        acfmax = acf[k];
                        kpk = k;
                    }
                }
                double sumsq = 0.0;
                int n = 0;
                for (int k = 7; k < kz; k++)
                {
                    if (Math.Abs(k - kpk) > 10)
                    {
                        sumsq = sumsq + (acf[k] * acf[k]);
                        n++;
                    }
                }
                if (n == 0) n = 1;
                double rms = Math.Sqrt(sumsq / n);
                if (rms == 0.0) rms = 1.0;
                for (int z = 0; z < NMSGMAX; z++) acf[z] = acf[z] / rms;
                double amax2 = 0.0;
                double acflim = 3.5;
                for (int i = 0; i < 13; i++)
                {
                    int k = 56 * np[i];
                    if (k > kz) break;
                    if (k >= NMSGMAX) break;
                    if (acf[k] > acflim && acf[k] > amax2)
                    {
                        amax2 = acf[k];
                        msglen = np[i];
                    }
                }
            }
            return msglen;
        }

        void decodems(Complex[] cdat, int npts, Complex[,] cww_, int i1, int nchar, double[,] s2_, char[] msg)
        {
            Complex z;
            int kpk = 0;
            for (int j = 0; j < nchar; j++)
            {
                int ia = i1 + (j) * 56;
                double smax = 0.0;
                for (int k = 0; k < 41; k++)
                {
                    int kk = k;
                    if (k == 40) kk = 57;
                    z = Complex.Zero;
                    for (int i = 0; i < 56; i++) z = z + cdat[ia + i] * Complex.Conjugate(cww_[kk, i]);
                    double ss = cabs(z);
                    s2_[j, k] = ss;
                    if (ss > smax)
                    {
                        smax = ss;
                        kpk = kk;
                    }
                }
                msg[j] = cc_JTMS_RX[kpk];
                if (kpk == 57) msg[j] = ' ';
            }
        }

        // piega s2 modulo la lunghezza del messaggio e decodifica
        static void foldms(double[,] s2_, int msglen, int nchar, char[] msg)
        {
            double[,] fs2_ = new double[39, 64];
            int[] nfs2 = new int[39];
            for (int j = 0; j < nchar; j++)
            {
                int jj = j % msglen;
                nfs2[jj] = nfs2[jj] + 1;
                for (int i = 0; i < 41; i++) fs2_[jj, i] = fs2_[jj, i] + s2_[j, i];
            }
            for (int w = 0; w < 400; w++) msg[w] = ' ';
            int kpk = 0;
            for (int j = 0; j < msglen; j++)
            {
                double smax = 0.0;
                for (int k = 0; k < 41; k++)
                {
                    if (fs2_[j, k] > smax)
                    {
                        smax = fs2_[j, k];
                        kpk = k;
                    }
                }
                if (kpk == 40) kpk = 57;
                msg[j] = cc_JTMS_RX[kpk];
                if (kpk == 57) msg[j] = ' ';
            }
        }

        void jtms(double[] dat, int dat_c_begin, int npts, int DFTol, double t2, int mswidth, int peak, int nrpt)
        {
            int max_count_msg = 46;
            string mssg = "";
            if (jtms_cdat == null)
            {
                jtms_cdat = new Complex[JTMS_NZ + 10];
                jtms_s = new double[JTMS_NZ + 10];
            }
            double[] s = jtms_s;
            Complex[] cdat = jtms_cdat;
            int nfft1;
            double f0 = 1155.46875;      // frequenza nominale del bit 0
            int nfreeze = 1;
            int mousedf = 0;
            double snrsq2;
            double[] r = new double[60000];
            int i1;
            int msglen = 0;
            double[,] s2_ = new double[400, 64];
            char[] msg = new char[400];
            int nchar;
            int nchk;
            for (int i = 0; i < 400; i++) msg[i] = ' ';

            double n = Math.Log((double)npts) / Math.Log(2.0) + 1.0;
            nfft1 = (int)Math.Pow(2, n);

            analytic(dat, dat_c_begin, npts, nfft1, s, cdat);
            snrsq2 = msdf(cdat, npts, (int)t2, nfft1, f0, nfreeze, mousedf, DFTol);

            double sq2lim = 7.0;
            if (snrsq2 < sq2lim) return;   // non JTMS

            tweak1(cdat, npts, -jtms_dfx, cdat);
            i1 = syncms(cdat, npts, cwb_jtms, r);
            msglen = lenms(r, npts);

            nchar = (npts - 55 - i1) / 56;
            if (nchar > 400) nchar = 400;
            decodems(cdat, npts, cw_jtms_, i1, nchar, s2_, msg);
            nchk = (int)Math.Max(20, (int)(1.5 * msglen));

            if (msglen == 0 || nchar < nchk)
            {
                mssg = new string(msg, 0, 400);
                mssg = FormatLongMsg(mssg, max_count_msg);
                f0 = 1155.46875 + jtms_dfx;
                Emit(new List<string>
                {
                    s_time, t2.ToString("F1", Inv), mswidth.ToString(Inv), peak.ToString(Inv), nrpt.ToString(Inv),
                    ((int)jtms_dfx).ToString(Inv), mssg, ((int)f0).ToString(Inv)
                });
            }
            if (msglen > 0 && nchar >= nchk)
            {
                foldms(s2_, msglen, nchar, msg);
                mssg = new string(msg, 0, msglen);
                mssg = FormatFoldMsg(mssg);
                bool f_align = false;
                mssg = AlignMsgSpecWord(mssg, "CQ", ref f_align);
                if (!f_align) mssg = AlignMsgSpecWord(mssg, "QRZ", ref f_align);
                if (!f_align) mssg = AlignMsgSpecWord(mssg, s_MyCall, ref f_align);
                mssg = RemWSpacesInside(mssg);
                mssg = RemBegEndWSpaces(mssg);
                f0 = 1155.46875 + jtms_dfx;
                Emit(new List<string>
                {
                    s_time, t2.ToString("F1", Inv), mswidth.ToString(Inv), peak.ToString(Inv), nrpt.ToString(Inv),
                    ((int)jtms_dfx).ToString(Inv), mssg, "* " + ((int)f0).ToString(Inv)
                });
            }
        }
    }
}
