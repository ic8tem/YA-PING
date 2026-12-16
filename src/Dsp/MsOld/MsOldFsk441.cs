// YA-PING - porting in C# di decoderfsk441.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Decoder FSK441: spec441, longx (detect, sync), chk441 (gen441, smo) e le probabilita' dei caratteri per la somma.
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace YAPING.Dsp.MsOld
{
    internal sealed partial class MsOldCore
    {
        // c_FSK441_RX e lookup_FSK441_TXRX di config_msg_all.h
        static readonly char[] c_FSK441_RX =
        {
            ' ','1','2','3','4','5','6','7','8','9','.',',','?','/',
            '#',' ','$','A','B','C','D',' ','F','G','H','I','J','K','L','M','N','O',
            'P','Q','R','S','T','U','V','W','X','Y',' ','0','E','Z','*','!'
        };
        static readonly int[] lookup_FSK441_TXRX =
        {
            13, 15, 17, 46, 47, 45, 44, 12, 11, 14,
            1,  2,  3,  4,  5,  6,  7,  8,  9, 10,
            16, 48, 18, 19, 20, 21, 22, 23, 24, 25,
            26, 27, 15, 47, 30, 14, 16, 42, 46, 35,
            36, 37, 21,  0, 11, 41, 10, 13, 43,  1,
            2,  3,  4,  5,  6,  7,  8,  9, 49, 56,
            52, 55, 54, 12, 63, 17, 18, 19, 20, 44,
            22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
            32, 33, 34, 35, 36, 37, 38, 39, 40, 41,
            45, 63
        };

        static int NSPD_FOM_MODE(int i) => i == 3 ? 35 : 25;
        static int LTONE_FOM_MODE(int i) => i == 3 ? 3 : 2;

        int noffset_fsk441_dfx;
        int only1_s_mode;
        readonly short[] itone_s_fsk = new short[84];
        int ndits_s;
        readonly Complex[] cfrag_s = new Complex[2100];
        double nbm_chk_ccf_, nbm_chk_sb_;
        readonly List<float[]> nbm_fsk_probs_ = new List<float[]>();
        readonly List<Fsk441Accum.Fragment> nbm_fsk_frags_ = new List<Fsk441Accum.Fragment>();
        Fsk441Accum.Constraint nbm_fsk_qso_ = new Fsk441Accum.Constraint();

        // buffer di lavoro (per istanza)
        readonly Complex[] det_c = new Complex[12000];
        readonly double[] y1 = new double[11026], y2 = new double[11026], y3 = new double[11026], y4 = new double[11026];
        readonly double[] sync_z = new double[65538 + 10];
        // in MSHV 512*1024 posti; qui basta nfft1 <= 32768 (ping al massimo di 2 s), allocati al primo uso
        const int CHK_NMAX = 65536;
        Complex[] chk_cdat;
        double[] chk_s, chk_work;
        readonly double[] chk_ccf_p = new double[12000];

        static double max_3double(double a, double b, double c)
        {
            double res = a;
            if (b > res) res = b;
            if (c > res) res = c;
            return res;
        }

        static int min_3int(int a, int b, int c)
        {
            int res = a;
            if (b < res) res = b;
            if (c < res) res = c;
            return res;
        }

        static double max_4double(double a, double b, double c, double d)
        {
            double res = a;
            if (b > res) res = b;
            if (c > res) res = c;
            if (d > res) res = d;
            return res;
        }

        // potenze ai toni con passi di un campione
        void detect(double[] data, int dat_count_begin, int npts, double f, double[] y, int mode)
        {
            Complex[] c = det_c;
            Complex csum;
            double dpha = twopi * f / DEC_SAMPLE_RATE;
            int NSPD = NSPD_FOM_MODE(mode);
            for (int i = 0; i < npts; i++)
            {
                double d = data[i + dat_count_begin];
                c[i] = new Complex(d * Math.Cos(dpha * (double)i), d * (-Math.Sin(dpha * (double)i)));
            }
            csum = Complex.Zero;
            for (int i = 0; i < NSPD; i++) csum = csum + c[i];
            y[0] = ps_hv(csum);
            for (int i = 1; i < npts - (NSPD - 1); i++)
            {
                csum = csum - c[i - 1] + c[i + NSPD - 1];
                y[i] = ps_hv(csum);
            }
        }

        int sync(double[] y1, double[] y2, double[] y3, double[] y4, int npts, int mode)
        {
            int jpk = 0;
            int NSPD = NSPD_FOM_MODE(mode);
            double[] zf = new double[110];
            double tmp1, tmp2;
            Complex csum;
            double[] z = sync_z;
            for (int i = 0; i < NSPD; i++) zf[i] = 0.0;
            for (int i = 0; i < npts; i++)
            {
                double a1_a = max_4double(y1[i], y2[i], y3[i], y4[i]);
                double a2_a;
                if (a1_a == y1[i]) a2_a = max_3double(y2[i], y3[i], y4[i]);
                else if (a1_a == y2[i]) a2_a = max_3double(y1[i], y3[i], y4[i]);
                else if (a1_a == y3[i]) a2_a = max_3double(y1[i], y2[i], y4[i]);
                else a2_a = max_3double(y1[i], y2[i], y3[i]);
                z[i] = 1.0e-6 * (a1_a - a2_a);
                int j = i % NSPD;
                zf[j] += z[i];
            }
            // fase del segnale a 441 Hz
            csum = Complex.Zero;
            for (int j = 0; j < NSPD; j++)
            {
                double pha1 = (double)(j) * (double)twopi / (double)NSPD;
                csum = csum + new Complex(zf[j] * Math.Cos(pha1), zf[j] * (-Math.Sin(pha1)));
            }
            tmp1 = csum.Imaginary;
            tmp2 = csum.Real;
            double pha = -Math.Atan2(tmp1, tmp2);
            jpk = (int)((double)NSPD * pha / twopi);
            if (jpk < 0) jpk = jpk + NSPD - 1;
            return jpk;
        }

        // spettro medio di un tratto (un ping); restituisce la frequenza del picco
        double spec441(double[] dat, int raw_in_c_begin, int jz, double[] s)
        {
            double f0 = 0.0;
            const int NFFT = 256;
            const int NR = NFFT + 2;
            const int NH = NFFT / 2;
            double[] x = new double[NR + 10];
            Complex[] c = new Complex[NH * 2 + 10];
            for (int i = 0; i < NH; i++) s[i] = 0.0;
            int nz = (int)((double)jz / NFFT);
            for (int n = 0; n < nz; n++)
            {
                int j = 0 + ((n) * NFFT) + raw_in_c_begin;
                move_da_to_da(dat, j, x, 0, NFFT);
                xfft(c, x, NFFT);
                for (int i = 0; i < NH; i++) s[i] += ps_hv(c[i]);
            }
            double smax = 0.0;
            double df = (double)DEC_SAMPLE_RATE / (double)(NFFT);
            double fac = 1.0 / (100.0 * (double)NFFT * nz);
            for (int i = 0; i < NH; i++)
            {
                s[i] = fac * s[i];
                if (s[i] > smax)
                {
                    smax = s[i];
                    f0 = (double)i * df;
                }
            }
            return f0;
        }

        // cerca la modulazione a 441 baud, si sincronizza e decodifica (al massimo 1 s)
        string longx(double[] dat, int dat_count_begin, int npts0, double[] ps, int DFTol, ref int msglen, double bauderr, int mode)
        {
            int NMAX = (int)DEC_SAMPLE_RATE;
            int NDMAX = NMAX / 25;
            double[] psmo = new double[Math.Max(25, 2 * DFTol / 40 + 10)];
            double[] wgt_plus = { 1.0, 4.0, 6.0, 4.0, 1.0 };   // wgt[-2..2]
            int[] dit = new int[441 + 5];
            int[] n4 = new int[3];
            int jpk = 0;
            int jsync = 0;
            int kpk = 0;
            for (int i = 0; i < NDMAX; i++) dit[i] = 0;

            int NSPD = NSPD_FOM_MODE(mode);
            int LTone = LTONE_FOM_MODE(mode);
            int NBaud = (int)(DEC_SAMPLE_RATE / (double)NSPD);
            int npts = (int)Math.Min(NMAX, npts0);
            double df = (double)DEC_SAMPLE_RATE / 256.0;
            double smax = 0.0;

            // frequenza del ping
            int ia = (int)((double)(((double)LTone * NBaud) - (double)DFTol) / df);
            int ib = (int)((double)(((double)LTone * NBaud) + (double)DFTol) / df);
            for (int i = ia; i <= ib; i++)
            {
                double sum = 0.0;
                for (int j = 0; j < 4; j++)
                {
                    int m = (int)((double)(((double)(i) * df) + (double)((double)(j) * NBaud)) / df);
                    for (int k1 = -2; k1 <= 2; k1++) sum += wgt_plus[k1 + 2] * ps[m + k1];
                }
                int k = i - ia + 0;
                psmo[k] = sum;
                if (sum > smax)
                {
                    smax = sum;
                    noffset_fsk441_dfx = (int)(((double)i * df) - (LTone * NBaud));
                    kpk = k;
                }
            }
            if (kpk > 0 && kpk < 19)
            {
                double dx = peakup(psmo[kpk - 1], psmo[kpk], psmo[kpk + 1]);
                noffset_fsk441_dfx = (int)((double)noffset_fsk441_dfx + (double)dx * df);
            }

            double f1 = (double)LTone * NBaud + (double)noffset_fsk441_dfx;
            double f2 = (double)(LTone + 1) * NBaud + (double)noffset_fsk441_dfx;
            double f3 = (double)(LTone + 2) * NBaud + (double)noffset_fsk441_dfx;
            double f4 = (double)(LTone + 3) * NBaud + (double)noffset_fsk441_dfx;

            detect(dat, dat_count_begin, npts, f1, y1, mode);
            detect(dat, dat_count_begin, npts, f2, y2, mode);
            detect(dat, dat_count_begin, npts, f3, y3, mode);
            detect(dat, dat_count_begin, npts, f4, y4, mode);

            // correzione della banda passante
            npts = npts - (NSPD - 0);
            for (int i = 0; i < npts; i++)
            {
                y1[i] = y1[i] * a1_;
                y2[i] = y2[i] * a2_;
                y3[i] = y3[i] * a3_;
                y4[i] = y4[i] * a4_;
            }
            jpk = sync(y1, y2, y3, y4, npts, mode);

            // decimazione per NSPD
            int ndits = npts / NSPD;
            for (int i = 0; i < ndits; i++)
            {
                y1[i] = y1[jpk + (i) * NSPD];
                y2[i] = y2[jpk + (i) * NSPD];
                y3[i] = y3[jpk + (i) * NSPD];
                y4[i] = y4[jpk + (i) * NSPD];
            }

            // fase mod 3 senza toni 3
            n4[0] = 0; n4[1] = 0; n4[2] = 0;
            for (int i = 0; i < ndits; i++)
            {
                double ymax = max_4double(y1[i], y2[i], y3[i], y4[i]);
                if (y1[i] == ymax) dit[i] = 0;
                if (y2[i] == ymax) dit[i] = 1;
                if (y3[i] == ymax) dit[i] = 2;
                if (y4[i] == ymax)
                {
                    dit[i] = 3;
                    int k = i % 3;
                    n4[k] = n4[k] + 1;
                }
            }
            int n4min = min_3int(n4[0], n4[1], n4[2]);
            if (n4min == n4[0]) jsync = 3;
            if (n4min == n4[1]) jsync = 1;
            if (n4min == n4[2]) jsync = 2;

            msglen = (int)(ndits / 3.0);
            msglen = Math.Min(msglen, 46);
            // IC8TEM (voce 150): probabilita' dei caratteri di ogni posizione per la somma dei ping
            nbm_fsk_probs_.Clear();
            if (nbm_fsk_accum && mode == 2)
            {
                for (int i = 0; i < msglen; i++)
                {
                    int j = (i) * 3 + jsync;
                    if (j + 2 >= ndits) break;
                    double[] e0 = { y1[j], y2[j], y3[j], y4[j] };
                    double[] e1 = { y1[j + 1], y2[j + 1], y3[j + 1], y4[j + 1] };
                    double[] e2 = { y1[j + 2], y2[j + 2], y3[j + 2], y4[j + 2] };
                    nbm_fsk_probs_.Add(Fsk441Accum.charProbs(e0, e1, e2));
                }
            }
            var msg = new StringBuilder();
            for (int i = 0; i < msglen; i++)
            {
                int j = (i) * 3 + jsync;
                int nc = 16 * dit[j] + 4 * dit[j + 1] + dit[j + 2];
                msg.Append(' ');
                if (nc <= 47 && nc >= 0) msg[i] = c_FSK441_RX[nc];
            }
            string m2 = RemWSpacesInside(msg.ToString());
            m2 = RemBegEndWSpaces(m2);
            return m2;
        }

        static int abc441(char[] msg, int count_msg, short[] itone)
        {
            for (int i = 0; i < count_msg; i++)
            {
                int j = (int)msg[i];
                if (j < 0 || j > 91) j = 32;
                int n = lookup_FSK441_TXRX[j];
                itone[3 * (i + 1) - 3] = (short)(n / 16 + 1);
                itone[3 * (i + 1) - 2] = (short)((n / 4) % 4 + 1);
                itone[3 * (i + 1) - 1] = (short)(n % 4 + 1);
            }
            return 3 * count_msg;
        }

        void gen441(short[] itone, int ndits, Complex[] cfrag, int mode)
        {
            int nspd = NSPD_FOM_MODE(mode);
            int LTone = LTONE_FOM_MODE(mode);
            double dt = 1.0 / DEC_SAMPLE_RATE;
            int k = 0;
            double df = (double)DEC_SAMPLE_RATE / nspd;
            double pha = 0.0;
            for (int m = 0; m < ndits; m++)
            {
                double freq = (LTone - 1 + itone[m]) * df;
                double dpha = twopi * freq * dt;
                for (int i = 0; i < nspd; i++)
                {
                    pha = pha + dpha;
                    cfrag[k] = new Complex(Math.Sin(pha), -Math.Cos(pha));
                    k++;
                }
            }
        }

        // media mobile della CCF; x ha l'origine in xo (ccf(-ia) di MSHV)
        static void smo(double[] x, int xo, int x_begin, int npts, double[] y, double nadd)
        {
            int nh = (int)(nadd / 2);
            for (int i = 1 + nh; i < npts - nh; i++)
            {
                double sum = 0.0;
                for (int j = -nh; j < nh; j++) sum = sum + x[xo + i + (j + x_begin)];
                y[i] = sum;
            }
            for (int i = 0; i < nh; i++) y[i] = 0.0;
            for (int i = npts - nh + 0; i < npts; i++) y[i] = 0.0;
            double fac = 1.0 / nadd;
            for (int i = 0; i < npts; i++) x[xo + i + x_begin] = fac * y[i];
        }

        // decoder FSK441 sperimentale di K1JT: DF dalla CCF dei 4 toni, poi aggancio al frammento <spazio>
        int chk441(double[] dat, int jz, double tstart, double width, int nfreeze, int mousedf,
                   int dftolerance, bool pick, int mode, ref double dfx_real_hv)
        {
            int nok = 0;
            if (chk_cdat == null)
            {
                chk_cdat = new Complex[CHK_NMAX + 10];
                chk_s = new double[CHK_NMAX + 10];
                chk_work = new double[CHK_NMAX];
            }
            Complex[] cdat = chk_cdat;
            Complex z;
            double[] s = chk_s;
            double[] ccf_p = chk_ccf_p;
            const int CO = 6000;   // ccf(i) = ccf_p[CO + i]
            int nspd = NSPD_FOM_MODE(mode);
            nbm_chk_ccf_ = 0.0;
            nbm_chk_sb_ = 0.0;

            if (only1_s_mode != mode)
            {
                gen441(itone_s_fsk, ndits_s, cfrag_s, mode);
                only1_s_mode = mode;
            }

            double ccf0 = 3.0;
            double sb0 = 0.75;
            if (pick) { ccf0 = 2.1; sb0 = 0.60; }

            int nsam = nspd * ndits_s;
            double dt = 1.0 / DEC_SAMPLE_RATE;
            int i0 = (int)((double)(tstart - 0.02) / dt);
            if (i0 < 0) i0 = 0;
            int npts = (int)(((double)(width + 0.06) / dt) + 1.0);
            npts = (int)Math.Min(npts, jz + 1 - i0);
            npts = (int)Math.Min(npts, 22050);

            double xn = Math.Log((double)npts) / Math.Log(2.0);
            int n = (int)xn;
            if (xn - n > 0.001) n++;
            int nfft1 = (int)Math.Pow(2, n);
            nfft1 = (int)Math.Max(nfft1, 4096);

            double df1 = (double)DEC_SAMPLE_RATE / (double)nfft1;
            double sbest = 0.0;
            double @base = 0.0;
            double[] work = chk_work;
            // work e' nuovo in MSHV: zero dove smo e pctile non scrivono
            Array.Clear(work, 0, Math.Min(work.Length, 2 * ((int)(dftolerance / df1)) + 8));
            Array.Clear(ccf_p, 0, ccf_p.Length);

            analytic(dat, i0, npts, nfft1, s, cdat);

            int ia = (int)((double)dftolerance / df1);
            i0 = 0;
            if (nfreeze != 0) i0 = (int)(mousedf / df1);
            double ccfmax = 0.0;
            for (int i = -ia; i < ia; i++)
            {
                if (mode == 2)
                    ccf_p[CO + i] = s[i0 + i + (int)(882.0 / df1)] + s[i0 + i + (int)(1323.0 / df1)] + s[i0 + i + (int)(1764.0 / df1)] + s[i0 + i + (int)(2205.0 / df1)];
                else
                    ccf_p[CO + i] = s[i0 + i + (int)(945.0 / df1)] + s[i0 + i + (int)(1260.0 / df1)] + s[i0 + i + (int)(1575.0 / df1)] + s[i0 + i + (int)(1890.0 / df1)];
            }
            // ccf(:-ia-1)=0, ccf(ia+1:)=0 (gia' a zero)

            double nadd = 2.0 * (int)(5.0 / df1) + 1.0;
            smo(ccf_p, CO, -ia, 2 * ia + 1, work, nadd);

            int ipk = 0;
            for (int i = -ia; i < ia; i++)
            {
                if (ccf_p[CO + i] > ccfmax)
                {
                    ccfmax = ccf_p[CO + i];
                    ipk = i0 + i;
                    dfx_real_hv = (double)ipk * df1;
                }
            }

            int ic = (int)Math.Min((220.0 / df1), ia);
            // pctile(ccf(ipk-ic),work,2*ic+1,50): work[2*ic+1] resta quello di smo
            {
                int nmax = 2 * ic + 1;
                for (int i = 0; i < nmax; i++) work[i] = ccf_p[CO + ipk - ic + i];
                sort(nmax, work);
                int j = (int)((double)nmax * 0.01 * 50);
                if (j < 0) j = 0;
                if (j > nmax - 1) j = nmax - 1;
                @base = work[j];
            }
            if (@base == 0.0) @base = 1.0;
            ccfmax = ccfmax / @base;
            nbm_chk_ccf_ = ccfmax;
            if (ccfmax < ccf0) goto c800;

            // DF noto: si porta alla frequenza standard e si cerca il DT del frammento
            tweak1(cdat, npts, -dfx_real_hv, cdat);
            for (int i = 0; i < npts - nsam; i++)
            {
                z = Complex.Zero;
                double a = 0.0;
                for (int j = 0; j < nsam; j++)
                {
                    a += cabs(cdat[j + i - 0]);
                    z += cdat[j + i - 0] * Complex.Conjugate(cfrag_s[j]);
                }
                if (a == 0.0) a = 1.0;
                double ss = cabs(z) / a;
                if (ss > sbest)
                {
                    sbest = ss;
                    ipk = i;
                }
            }
            if (sbest < sb0) goto c800;
            nok = 1;
        c800:
            nbm_chk_sb_ = sbest;
            return nok;
        }
    }
}
