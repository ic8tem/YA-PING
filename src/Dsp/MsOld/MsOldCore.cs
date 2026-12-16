// YA-PING - porting in C# di decoderms.cpp e decoderms.h di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Parte comune di FSK441 (modo MSHV 2) e JTMS (modo 1): SetDecode, StrtDecode (ZAP, livello), wsjt1_mtdecode,
// spec2d, bzap, avesp2/flatten/ps, dtrim e gli aiuti (ssort, pctile, indexx, smooth, ping, analytic, tweak1).
// Omessi: segnali Qt, thread, colori, PSK reporter, tempo reale (rtd), decodifica col clic (pick sempre falso).
// Memoria non inizializzata letta da MSHV (fuori dai limiti in ssort, buffer nuovi): qui vale zero, come la
// prima decodifica di un processo (verificato con gdb sull'eseguibile originale).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace YAPING.Dsp.MsOld
{
    internal sealed partial class MsOldCore
    {
        const double DEC_SAMPLE_RATE = 11025.0;
        const int STATIC_DAT_COUNT = 30 * 11025;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly double twopi = 8.0 * Math.Atan(1.0);
        readonly int s_mode;              // 1 = JTMS, 2 = FSK441
        readonly F2a f2a = new F2a();

        int G_MinSigdB = 1;
        int G_DfTolerance = 400;
        bool s_nzap;
        string s_time = "000000";
        readonly double s_in_istart = 0.0;
        string s_MyCall = "NOT__EXIST";
        double a1_, a2_, a3_, a4_;
        double s_basevb;
        int s_static_dat_count;

        // dati del periodo (con margine a zero dopo la fine: MSHV legge qualche campione oltre count)
        readonly int[] raw_in_s = new int[STATIC_DAT_COUNT + 4096];
        readonly double[] static_dat0 = new double[STATIC_DAT_COUNT + 4096];

        List<MsDecode> outList = new List<MsDecode>();

        // IC8TEM (valori di MSHV in NBMODES, come tools/mshv_ms/ms_ndecode)
        internal int nbm_fsk_min_width_ms = 40;
        internal bool nbm_fsk_partial = false;
        internal double nbm_fsk_partial_max_s = 0.12;
        internal bool nbm_fsk_accum = true;
        internal double nbm_fsk_accum_ccf_min = 1.5;

        public MsOldCore(int mode)
        {
            s_mode = mode;
            setupms();
            only1_s_mode = 0;
            for (int i = 0; i < 84; i++) itone_s_fsk[i] = 0;
            ndits_s = abc441(new[] { ' ' }, 1, itone_s_fsk);
        }

        // ---------------- SetDecode + StrtDecode ----------------
        public List<MsDecode> Decode(int[] raw, MsDecodeOptions o)
        {
            outList = new List<MsDecode>();
            if (raw == null) return outList;
            int count_q = raw.Length;
            if (count_q < 1024) return outList;   // come MSHV

            s_time = o.Time ?? "000000";
            G_MinSigdB = o.MinSigDb;          // SetDfSdb
            G_DfTolerance = o.DfTolerance;
            s_nzap = o.Zap;                   // SetZap
            s_MyCall = string.IsNullOrEmpty(o.MyCall) ? "NOT__EXIST" : o.MyCall;   // SetWords
            nbm_fsk_qso_ = Fsk441Accum.makeConstraint(o.MyCall ?? "", o.HisCall ?? "");   // nbmSetFskQso

            s_static_dat_count = (int)Math.Min(30 * DEC_SAMPLE_RATE, count_q);
            double sum = 0.0;
            for (int i = 0; i < s_static_dat_count; ++i) sum = sum + raw[i];
            int nave = (int)(sum / (double)s_static_dat_count);
            for (int i = 0; i < s_static_dat_count; ++i) raw_in_s[i] = raw[i] - nave;
            if (s_static_dat_count > 14 * DEC_SAMPLE_RATE) dtrim(raw_in_s, s_static_dat_count);

            sum = 0.0;
            for (int i = 0; i < s_static_dat_count; ++i)
            {
                static_dat0[i] = (double)raw_in_s[i] * 0.000390625;
                sum = sum + static_dat0[i];
            }
            double ave = sum / (double)s_static_dat_count;
            for (int j = 0; j < s_static_dat_count; ++j) static_dat0[j] = (static_dat0[j] - ave);
            Array.Clear(static_dat0, s_static_dat_count, static_dat0.Length - s_static_dat_count);

            StrtDecode();
            return outList;
        }

        void StrtDecode()
        {
            if (s_nzap)
            {
                double[] fzap = new double[200];
                bool nfrz = false;
                int MouseDF = 0;
                // s_mousebutton==0: lo spettro medio si fa sul periodo stesso (oltre 100000 campioni)
                if (s_static_dat_count > 100000)
                    avesp2(static_dat0, s_static_dat_count, 2, s_mode, nfrz, MouseDF, G_DfTolerance, fzap);
                int nadd = 1;
                bzap(static_dat0, s_static_dat_count, nadd, s_mode, fzap);
            }

            double sq = 0.0;
            for (int j = 0; j < s_static_dat_count; j++) sq = sq + static_dat0[j] * static_dat0[j];
            double avesq = (double)sq / s_static_dat_count;
            s_basevb = db(avesq) - 44.0;
            if (avesq == 0.0) return;
            // nforce=1: nessun controllo di s_basevb

            if (s_mode == 2 || s_mode == 3)
            {
                double sigma = 0.0;
                spec2d(static_dat0, s_static_dat_count, ref sigma);
                if (sigma < 0.0) return;
            }
            wsjt1_mtdecode(static_dat0, s_static_dat_count);
        }

        void Emit(List<string> list) => outList.Add(new MsDecode { Columns = list.ToArray() });

        // ---------------- aiuti numerici ----------------
        static double ps_hv(Complex z) => z.Real * z.Real + z.Imaginary * z.Imaginary;

        static double db(double x)
        {
            double db = -99.0;
            if (x > 1.259e-10)
            {
                if (x < 0.000001) x = 0.000001;
                db = 10.0 * Math.Log10(x);
            }
            return db;
        }

        static double peakup(double ym, double y0, double yp)
        {
            double b = (yp - ym) / 2.0;
            double c = (yp + ym - (2 * y0)) / 2.0;
            if (c == 0.0) c = 0.0000001;
            return -b / (2.0 * c);
        }

        // cabs di glibc (hypot senza FMA, stesso arrotondamento)
        static double cabs(Complex z) => Hypot(z.Real, z.Imaginary);

        static double Hypot(double x, double y)
        {
            if (double.IsInfinity(x) || double.IsInfinity(y)) return double.PositiveInfinity;
            if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
            x = Math.Abs(x); y = Math.Abs(y);
            double ax = x < y ? y : x, ay = x < y ? x : y;
            const double SCALE = 2.4099198651028841e-181;      // 0x1p-600
            const double LARGE_VAL = 6.7039039649712985e+153;  // 0x1p+511
            const double TINY_VAL = 1.4916681462400413e-154;   // 0x1p-511
            const double EPS = 5.5511151231257827e-17;         // 0x1p-54
            if (ax > LARGE_VAL)
            {
                if (ay <= ax * EPS) return ax + ay;
                return HypotKernel(ax * SCALE, ay * SCALE) / SCALE;
            }
            if (ay < TINY_VAL)
            {
                if (ax >= ay / EPS) return ax + ay;
                return HypotKernel(ax / SCALE, ay / SCALE) * SCALE;
            }
            if (ay <= ax * EPS) return ax + ay;
            return HypotKernel(ax, ay);
        }

        static double HypotKernel(double ax, double ay)
        {
            double t1, t2;
            double h = Math.Sqrt(ax * ax + ay * ay);
            if (h <= 2.0 * ay)
            {
                double delta = h - ay;
                t1 = ax * (2.0 * delta - ax);
                t2 = (delta - 2.0 * (ax - ay)) * delta;
            }
            else
            {
                double delta = h - ax;
                t1 = 2.0 * delta * (ax - 2.0 * ay);
                t2 = (4.0 * delta - ay) * ay + delta * delta;
            }
            h -= (t1 + t2) / (2.0 * h);
            return h;
        }

        void analytic(double[] d, int d_count_begin, int npts, int nfft, double[] s, Complex[] c)
        {
            int nh = nfft / 2;
            double fac = (double)2.0 / nfft;
            for (int i = 0; i < npts; i++) c[i] = new Complex(fac * d[i + d_count_begin], 0.0);
            for (int j = npts; j < nfft; j++) c[j] = Complex.Zero;
            f2a.four2a_c2c(c, nfft, -1, 1);               // FFT avanti
            for (int x = 0; x < nh; x++) s[x] = ps_hv(c[x]);
            c[0] = new Complex(0.5 * c[0].Real, 0.5 * c[0].Imaginary);
            for (int y = nh + 1; y < nfft; y++) c[y] = Complex.Zero;
            f2a.four2a_c2c(c, nfft, 1, 1);                // FFT indietro
        }

        static void move_da_to_da(double[] x, int begin_x, double[] y, int begin_y, int y_end)
        {
            for (int i = 0; i < y_end; i++) y[i + begin_y] = x[i + begin_x];
        }

        static void smooth(double[] x, int nz)
        {
            double x0 = x[0];
            for (int i = 1; i < nz - 1; i++)
            {
                double x1 = x[i];
                x[i] = 0.5 * x[i] + 0.25 * (x0 + x[i + 1]);
                x0 = x1;
            }
        }

        static int ping(double[] s, int nz, double dtbuf, int slim, double wmin, double[,] pingdat_)
        {
            int nping = 0;
            double peak = 0.0;
            bool inside = false;
            double snrlim = (double)Math.Pow(10.0, (0.1 * (double)slim)) - 1.0;
            double sdown = 10.0 * Math.Log10(0.25 * snrlim + 1.0);
            int i0 = 0;
            double tstart = 0.0;
            for (int i = 1; i < nz; i++)
            {
                if (s[i] >= (double)slim && !inside)
                {
                    i0 = i;
                    tstart = (double)i0 * dtbuf;
                    inside = true;
                    peak = 0.0;
                }
                if (inside && s[i] > peak) peak = s[i];
                if (inside && (s[i] < sdown || i == nz - 1))
                {
                    if (i > i0)
                    {
                        if (dtbuf * (double)(i - i0) >= wmin)
                        {
                            pingdat_[nping, 0] = tstart;
                            pingdat_[nping, 1] = dtbuf * (double)(i - i0);
                            pingdat_[nping, 2] = peak;
                            if (nping < 99) nping++;
                        }
                        inside = false;
                        peak = 0.0;
                    }
                }
            }
            return nping;
        }

        void xfft(Complex[] c, double[] d, int nfft)
        {
            f2a.four2a_d2c(c, d, nfft, -1, 0);   // da reale a complessa
        }

        // SLATEC ssort come in MSHV: con i=0, j=n ordina anche x[n] (un elemento oltre la fine, x deve avere n+1 posti)
        static void ssort(double[] x, double[] y, int n, int kflag)
        {
            double r, t, tt, tty, ty;
            int i, ij, j, k, kk, l, m, nn;
            int[] il = new int[21];
            int[] iu = new int[21];
            nn = n;
            if (nn < 1) return;
            kk = Math.Abs(kflag);
            if (kk != 1 && kk != 2) return;
            if (kflag <= -1)
                for (i = 0; i < nn; i++) x[i] = -x[i];
            t = 0; ty = 0; k = 0; l = 0; ij = 0;
            if (kk >= 2) goto c100;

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
            if (k <= l)
            {
                tt = x[l]; x[l] = x[k]; x[k] = tt;
                goto c40;
            }
            if (l - i > j - k) { il[m] = i; iu[m] = l; i = k; m = m + 1; }
            else { il[m] = k; iu[m] = j; j = l; m = m + 1; }
            goto c70;
        c60:
            m = m - 1;
            if (m == 0) goto c190;
            i = il[m];
            j = iu[m];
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

        c100:
            m = 1; i = 0; j = nn; r = 0.375e0;
        c110:
            if (i == j) goto c150;
            if (r <= 0.5898437e0) r = r + 3.90625e-2;
            else r = r - 0.21875e0;
        c120:
            k = i;
            ij = i + (int)((j - i) * r);
            t = x[ij];
            ty = y[ij];
            if (x[i] > t)
            {
                x[ij] = x[i]; x[i] = t; t = x[ij];
                y[ij] = y[i]; y[i] = ty; ty = y[ij];
            }
            l = j;
            if (x[j] < t)
            {
                x[ij] = x[j]; x[j] = t; t = x[ij];
                y[ij] = y[j]; y[j] = ty; ty = y[ij];
                if (x[i] > t)
                {
                    x[ij] = x[i]; x[i] = t; t = x[ij];
                    y[ij] = y[i]; y[i] = ty; ty = y[ij];
                }
            }
        c130:
            l = l - 1;
            if (x[l] > t) goto c130;
        c140:
            k = k + 1;
            if (x[k] < t) goto c140;
            if (k <= l)
            {
                tt = x[l]; x[l] = x[k]; x[k] = tt;
                tty = y[l]; y[l] = y[k]; y[k] = tty;
                goto c130;
            }
            if (l - i > j - k) { il[m] = i; iu[m] = l; i = k; m = m + 1; }
            else { il[m] = k; iu[m] = j; j = l; m = m + 1; }
            goto c160;
        c150:
            m = m - 1;
            if (m == 0) goto c190;
            i = il[m];
            j = iu[m];
        c160:
            if (j - i >= 1) goto c120;
            if (i == 1) goto c110;
            i = i - 1;
        c170:
            i = i + 1;
            if (i == j) goto c150;
            t = x[i + 1];
            ty = y[i + 1];
            if (x[i] <= t) goto c170;
            k = i;
        c180:
            x[k + 1] = x[k];
            y[k + 1] = y[k];
            k = k - 1;
            if (t < x[k]) goto c180;
            x[k + 1] = t;
            y[k + 1] = ty;
            goto c170;
        c190:
            if (kflag <= -1)
                for (i = 0; i < nn; i++) x[i] = -x[i];
        }

        static void sort(int n, double[] arr)
        {
            ssort(arr, null, n, 1);
        }

        /// <summary>tmp deve avere almeno nmax+1 posti: tmp[nmax] e' l'elemento in piu' che ssort ordina.</summary>
        static double pctile(double[] x, int begin_x, double[] tmp, int nmax, double npct)
        {
            for (int i = 0; i < nmax; i++) tmp[i] = x[i + begin_x];
            sort(nmax, tmp);
            int j = (int)((double)nmax * 0.01 * npct);
            if (j < 0) j = 0;
            if (j > nmax - 1) j = nmax - 1;
            return tmp[j];
        }

        void tweak1(Complex[] ca, int jz, double f0, Complex[] cb)
        {
            Complex w = new Complex(1.0, 1.0);
            double dphi = twopi * f0 / DEC_SAMPLE_RATE;
            Complex wstep = new Complex(Math.Cos(dphi), Math.Sin(dphi));
            for (int i = 0; i < jz; i++)
            {
                w = w * wstep;
                cb[i] = w * ca[i];
            }
        }

        // brr e indx1 sono locali non inizializzati in MSHV: il posto n (letto da ssort) vale zero
        static void indexx(int n, double[] arr, int[] indx)
        {
            const int NMAX = 3000;
            if (n > NMAX) return;
            double[] brr = new double[n + 1];
            double[] indx1 = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                brr[i] = arr[i];
                indx1[i] = i;
            }
            ssort(brr, indx1, n, 2);
            for (int i = 0; i < n; i++) indx[i] = (int)indx1[i];
        }

        // ---------------- wsjt1_mtdecode ----------------
        void wsjt1_mtdecode(double[] raw_in, int count_in)
        {
            int nstep = 221;
            int istep = 221;
            int nz = count_in / nstep;
            int nzz = Math.Max(3100, nz + 1);
            double[] sigdb = new double[nzz];
            double base1;
            double[] work = new double[nzz];
            int nping = 0;

            int MinWidth = 40;
            // IC8TEM (voce 110): in FSK441 la larghezza minima si regola
            if (s_mode == 2 || s_mode == 3) MinWidth = nbm_fsk_min_width_ms < 20 ? 20 : nbm_fsk_min_width_ms;
            int slim = G_MinSigdB;
            if (slim < -2) slim = -2;

            int DFTol = G_DfTolerance;
            int nf1 = -G_DfTolerance;
            int nf2 = G_DfTolerance;
            double wmin = 0.001 * (double)MinWidth * (19.95 / 20.0);
            double[,] pingdat_ = new double[100, 3];
            double dt = 1.0 / DEC_SAMPLE_RATE;
            double[] ps = new double[128];
            double mswidth = 0.0;
            int nrpt;
            double peak;
            int[] indx = new int[nzz];
            int msglen = 0;
            double bauderr = 0.0;
            noffset_fsk441_dfx = 0;
            // IC8TEM (voce 150): ping FSK441 del periodo per la somma
            bool nbmAccum = nbm_fsk_accum && s_mode == 2;
            List<string> nbmShown = new List<string>();
            nbm_fsk_frags_.Clear();

            // potenza a passi di 20 ms per cercare i ping
            double dtbuf = (double)istep / DEC_SAMPLE_RATE;
            for (int n = 0; n < nz; n++)
            {
                double s = 0.0;
                int ib = (n + 1) * istep;
                int ia = ib - istep + 0;
                for (int i = ia; i < ib; i++) s += raw_in[i] * raw_in[i];
                sigdb[n] = ((double)s / (double)istep);
            }

            // toglie il transitorio iniziale
            {
                indexx(nz, sigdb, indx);
                int imax = 0;
                for (int i = 0; i < 50; i++)
                {
                    if (indx[i] > 50) goto c10;
                    imax = Math.Max(imax, indx[i]);
                }
            c10:
                for (int i = 0; i < 50; i++)
                {
                    if (indx[nz - 1 - i] > 50) goto c20;
                    imax = Math.Max(imax, indx[nz - 1 - i]);
                }
            c20:
                imax += 6;
                base1 = sigdb[indx[nz / 2]];
                for (int i = 0; i < imax; i++) sigdb[i] = base1;
            }
            smooth(sigdb, nz);
            base1 = pctile(sigdb, 0, work, nz, 50);   // work[nz] = 0 (locale nuovo)
            if (base1 < 10000.0) base1 *= 1.6;
            if (base1 == 0.0) base1 = 1.0;
            for (int i = 0; i < nz; i++) sigdb[i] = db(sigdb[i] / base1) - 1.0;
            nping = ping(sigdb, nz, dtbuf, slim, wmin, pingdat_);

            for (int iping = 0; iping < nping; iping++)
            {
                string msg = "";
                bool nbmPartial = false;
                int dfx_all = 0;
                double f0 = 0.0;
                double tstart = pingdat_[iping, 0];
                double width = pingdat_[iping, 1];
                peak = pingdat_[iping, 2];
                mswidth = 10 * (int)(100.0 * width);

                int jj = (int)((double)(tstart - 0.02) / dt);
                if (jj < 0) jj = 0;
                int jjz;
                if (s_mode == 3) jjz = (int)(((double)(width + 0.18) / dt) + 1.0);
                else jjz = (int)(((double)(width + 0.05) / dt) + 1.0);
                jjz = (int)Math.Min(jjz, count_in + 1 - jj);

                // rapporto
                double nwidth = 0.0;
                if (width >= 0.0) nwidth = 2;
                if (width >= 0.5) nwidth = 3;
                if (width >= 1.0) nwidth = 4;
                if (width >= 5.0) nwidth = 5;
                int nstrength = 6;
                if (peak >= 5.0) nstrength = 7;
                if (peak >= 11.0) nstrength = 8;
                if (peak >= 15.0) nstrength = 9;
                nrpt = (int)(10 * nwidth + nstrength);
                double t2 = tstart + dt * (s_in_istart);

                if (s_mode == 2 || s_mode == 3)
                {
                    // (IC8TEM voce 210, scarto degli impulsi: spento come in ms_ndecode, non portato)
                    f0 = spec441(raw_in, jj, jjz, ps);
                    msg = longx(raw_in, jj, jjz, ps, DFTol, ref msglen, bauderr, s_mode);
                    dfx_all = (int)noffset_fsk441_dfx;
                    int nfreeze = 0;
                    int mousedf = 0;
                    int nok = 0;
                    double dfx_real_hv = 0.0;
                    nok = chk441(raw_in, count_in, tstart, width, nfreeze, mousedf, DFTol, false, s_mode, ref dfx_real_hv);
                    // IC8TEM (voce 150): ping per la somma del periodo
                    if (nbmAccum && msglen >= 3 && nbm_chk_ccf_ >= nbm_fsk_accum_ccf_min && dfx_real_hv >= nf1 && dfx_real_hv <= nf2
                        && nbm_fsk_probs_.Count >= 3)
                    {
                        var fr = new Fsk441Accum.Fragment();
                        fr.probs = new List<float[]>(nbm_fsk_probs_);
                        fr.weight = nbm_chk_ccf_;
                        fr.df = dfx_real_hv;
                        fr.t = t2;
                        fr.ms = (int)mswidth;
                        fr.db = (int)peak;
                        fr.f0 = f0;
                        nbm_fsk_frags_.Add(fr);
                        if (nbm_fsk_frags_.Count > 24)
                        {
                            int w = 0;
                            for (int q = 1; q < nbm_fsk_frags_.Count; q++)
                                if (nbm_fsk_frags_[q].weight < nbm_fsk_frags_[w].weight) w = q;
                            nbm_fsk_frags_.RemoveAt(w);
                        }
                    }
                    if (msglen == 0) continue;   // non FSK441
                    if (nok == 0)
                    {
                        // IC8TEM (voce 110): parziali dei ping corti (spenti come in MSHV)
                        if (nbm_fsk_partial && width <= nbm_fsk_partial_max_s && nbm_chk_ccf_ >= 2.1 && nbm_chk_sb_ >= 0.60)
                            nbmPartial = true;
                        else
                            continue;
                    }
                    if ((dfx_all < nf1 || dfx_all > nf2)) continue;
                    dfx_all = (int)dfx_real_hv;
                }

                if (s_mode == 1)
                {
                    int jjzz = (int)Math.Min(jjz, 2 * DEC_SAMPLE_RATE);   // al massimo 2 s
                    jtms(raw_in, jj, jjzz, DFTol, t2, (int)mswidth, (int)peak, nrpt);
                    continue;
                }

                var list = new List<string>
                {
                    s_time, t2.ToString("F1", Inv), FormatG(mswidth), ((int)peak).ToString(Inv),
                    nrpt.ToString(Inv), dfx_all.ToString(Inv), msg, ((int)f0).ToString(Inv)
                };
                if (s_mode == 2 || s_mode == 3) list.Add(nbmPartial ? "p" : "");
                Emit(list);
                if (nbmAccum) nbmShown.Add(msg);
            }

            // IC8TEM (voce 150): somma dei ping deboli dello stesso periodo (righe con colonna 8 = "a")
            if (nbmAccum && nbm_fsk_frags_.Count >= 2)
            {
                var res = Fsk441Accum.accumulate(nbm_fsk_frags_, nbm_fsk_qso_, nbmShown);
                foreach (var r in res)
                {
                    double pk = r.db;
                    int nrptA = 10 * (r.ms >= 1000 ? 4 : r.ms >= 500 ? 3 : 2) + (pk >= 15.0 ? 9 : pk >= 11.0 ? 8 : pk >= 5.0 ? 7 : 6);
                    var list = new List<string>
                    {
                        s_time, r.t.ToString("F1", Inv), r.ms.ToString(Inv), r.db.ToString(Inv),
                        nrptA.ToString(Inv), ((int)Math.Round(r.df, MidpointRounding.AwayFromZero)).ToString(Inv),
                        r.text, ((int)r.f0).ToString(Inv), "a"
                    };
                    Emit(list);
                }
            }
        }

        // QString::arg(double) (formato 'g', 6 cifre) per i valori interi della larghezza
        static string FormatG(double v)
        {
            if (v == Math.Floor(v) && Math.Abs(v) < 1e6) return ((long)v).ToString(Inv);
            return v.ToString("G6", Inv);
        }

        // ---------------- spec2d ----------------
        double[] s2d_ = new double[3100 * 64];

        void spec2d(double[] data, int jz, ref double sigma)
        {
            const int NFFT = 256;
            const int NR = NFFT + 2;
            const int NH = NFFT / 2;
            int NQ = NFFT / 4;
            double[] w1 = new double[7];
            double[] w2 = new double[8];   // w2[7]: posto oltre la fine (riempimento a zero sullo stack di MSHV)
            double[] ps2 = new double[128];
            double[] x = new double[NR];
            Complex[] c = new Complex[NR];
            int nstep = 221;
            int nz = jz / nstep - 0;
            double[] s = new double[Math.Max(3100, nz + 1)];
            int[] indx = new int[Math.Max(3100, nz + 1)];
            double[] psavg0 = new double[128];
            double[] psavg = new double[128];
            if (s2d_.Length < nz * 64) s2d_ = new double[nz * 64];
            double[] s2_ = s2d_;
            double df = (double)DEC_SAMPLE_RATE / (double)NFFT;
            double afac;
            double smaxx;
            int bins = 5;

            for (int n = 0; n < nz; n++)
            {
                int j = (n) * nstep;
                move_da_to_da(data, j, x, 0, NFFT);
                xfft(c, x, NFFT);
                double sum1 = 0.0;
                for (int i = 0; i < NQ; i++)
                {
                    s2_[n * 64 + i] = ps_hv(c[bins + i]);
                    sum1 = sum1 + s2_[n * 64 + i];
                }
                s[n] = sum1 / (double)NQ;
                for (int i = 0; i < NH; i++) psavg0[i] = psavg0[i] + ps_hv(c[i]);
            }

            for (int i = 0; i < NH; i++)
            {
                psavg0[i] = 3.0e-5 * psavg0[i] / (double)nz;
                double f = df * (double)(i + 0);
                double fac = 1.0;
                if (f < 300.0) fac = f / 300.0;
                if (f > 3000.0) fac = Math.Max(0.00333, (3300.0 - f) / 300.0);
                psavg0[i] = (fac * fac) * psavg0[i];
            }

            // spettro medio dal 25% piu' debole
            indexx(nz, s, indx);
            for (int j = 0; j < nz / 4; j++)
            {
                int k = indx[j];
                for (int i = 0; i < NQ; i++) ps2[i + bins] = ps2[i + bins] + s2_[k * 64 + i];
            }
            ps2[0] = ps2[4];
            ps2[1] = ps2[4];
            ps2[2] = ps2[4];
            ps2[3] = ps2[4];

            double sum = 0.0;
            for (int i = bins; i < 59; i++) sum = sum + ps2[i];
            if (sum == 0.0)
            {
                sigma = -999.0;
                return;
            }

            smaxx = 0.0;
            for (int i = 3; i < NQ; i++)
            {
                sum = 0.0;
                for (int k = 0; k < 7; k++)
                {
                    w1[k] = ps2[i + k - 3];
                    sum = sum + w1[k];
                }
                double ave = sum / 7.0;
                if (i >= 13 && i <= 58)
                {
                    pctile(w1, 0, w2, 7, 50);
                    ave = 0.25 * (w2[0] + w2[1] + w2[2] + w2[3]);
                }
                psavg[i] = ave;
                smaxx = Math.Max(psavg[i], smaxx);
            }

            a1_ = 1.0;
            a2_ = psavg[(int)(2 * 441 / df)] / psavg[(int)(3 * 441 / df)];
            a3_ = psavg[(int)(2 * 441 / df)] / psavg[(int)(4 * 441 / df)];
            a4_ = psavg[(int)(2 * 441 / df)] / psavg[(int)(5 * 441 / df)];
            afac = 4.0 / (a1_ + a2_ + a3_ + a4_);
            a1_ = afac * a1_;
            a2_ = afac * a2_;
            a3_ = afac * a3_;
            a4_ = afac * a4_;

            for (int i = 0; i < NQ; i++)
                for (int j = 0; j < nz; j++)
                    s2_[j * 64 + i] = s2_[j * 64 + i] / Math.Max(psavg[i + bins], 0.01 * smaxx);

            sum = 0.0;
            for (int i = 8; i < 52; i++)
                for (int j = 0; j < nz; j++)
                    sum = sum + s2_[j * 64 + i];
            sigma = sum / (double)(44 * nz);
        }

        // ---------------- ZAP: bzap, ps, flatten, avesp2 ----------------
        void bzap(double[] dat, int jz, int nadd, int mode, double[] fzap)
        {
            double xn = Math.Log((double)jz) / Math.Log(2.0);
            int n = (int)xn;
            if ((xn - n) > 0.0) n++;
            int nfft = (int)Math.Pow(2, n);
            double[] x = new double[nfft + 10];
            Complex[] c = new Complex[nfft + 10];
            if (nadd == 0) nadd = 1;
            int nh = nfft / nadd;
            int nq = nh / 2;
            for (int i = 0; i < jz; i++) x[i] = dat[i];
            xfft(c, x, nfft);

            double df = DEC_SAMPLE_RATE / (double)(nadd * nfft);
            if (mode == 7 || mode == 8 || mode == 9) df = DEC_SAMPLE_RATE / (double)(2 * nadd * nfft);
            double tol = 10.0;
            int itol = (int)(2.0 / df);
            for (int izap = 0; izap < 200; izap++)
            {
                if (fzap[izap] == 0.0) break;
                int ia1 = (int)((fzap[izap] - tol) / df);
                int ib1 = (int)((fzap[izap] + tol) / df);
                double smax = 0.0;
                int ipk = 0;
                for (int i = ia1 + 0; i <= ib1 + 0; i++)
                {
                    double s = ps_hv(c[i]);
                    if (s > smax) { smax = s; ipk = i; }
                }
                fzap[izap] = df * (ipk - 0);
                for (int i = ipk - itol; i <= ipk + itol; i++) c[i] = Complex.Zero;
            }

            int ia = (int)(70.0 / df);
            for (int i = 0; i < ia; i++) c[i] = Complex.Zero;
            ia = (int)(2700.0 / df);
            for (int i = ia; i < nq + 0; i++) c[i] = Complex.Zero;
            for (int i = 1; i < nq; i++) c[nh + 1 - i] = Complex.Conjugate(c[i]);

            f2a.four2a_d2c(c, x, nh, 1, -1);
            double fac = (double)1.0 / nfft;
            for (int i = 0; i < jz / nadd; i++) dat[i] = fac * x[i];
        }

        void ps(double[] dat, int dat_begin, int nfft, double[] s, double[] x, Complex[] c)
        {
            int nh = nfft / 2;
            for (int i = 0; i < nfft; i++) x[i] = dat[i + dat_begin] / 128.0;
            xfft(c, x, nfft);
            double fac = (double)1.0 / nfft;
            for (int i = 0; i < nh; i++) s[i] = fac * ps_hv(c[i]);
        }

        const int S2Z = 558;

        void flatten(double[] s2_, int nbins, int jz, double[] psa, double[] @ref, double[] birdie, double[] variance)
        {
            double[] ref2 = new double[751];   // ref2[jz]: locale non inizializzato in MSHV, qui zero
            double[] power = new double[750];
            double facmax;
            int kpk;
            int nsum;
            for (int j = 0; j < jz; j++)
            {
                double s = 0.0;
                for (int i = 0; i < nbins; i++) s = s + s2_[j * S2Z + i];
                power[j] = s;
            }
            double xmedian = pctile(power, 0, ref2, jz, 50);
            if (jz < 5) return;

            for (int i = 0; i < nbins; i++)
            {
                double s = 0.0;
                nsum = 0;
                for (int j = 0; j < jz; j++)
                    if (power[j] <= xmedian) { s = s + s2_[j * S2Z + i]; nsum++; }
                if (nsum == 0) nsum = 1;
                s = (double)s / nsum;
                if (s == 0.0) s = 1.0;
                double sq = 0.0;
                for (int j = 0; j < jz; j++)
                    if (power[j] <= xmedian)
                        sq = sq + (((s2_[j * S2Z + i] / s) - 1.0) * ((s2_[j * S2Z + i] / s) - 1.0));
                variance[i] = (double)sq / nsum;
            }

            for (int i = 0; i < nbins; i++) { psa[i] = 0.0; @ref[i] = 0.0; }
            nsum = 0;
            for (int j = 0; j < jz; j++)
            {
                for (int i = 0; i < nbins; i++) psa[i] = psa[i] + s2_[j * S2Z + i];
                if (power[j] <= xmedian)
                {
                    for (int i = 0; i < nbins; i++) @ref[i] = @ref[i] + s2_[j * S2Z + i];
                    nsum++;
                }
            }
            if (nsum == 0) nsum = 1;
            for (int i = 0; i < nbins; i++)
            {
                psa[i] = (double)psa[i] / jz;
                @ref[i] = (double)@ref[i] / nsum;
                birdie[i] = @ref[i];
            }

            kpk = 0;
            for (int i = 3; i < nbins - 3; i++)
            {
                double rmax = -1.0e10;
                for (int k = i - 3; k < i + 3; k++)
                    if (@ref[k] > rmax) { rmax = @ref[k]; kpk = k; }
                double sum = 0.0;
                nsum = 0;
                for (int k = i - 3; k < i + 3; k++)
                    if (Math.Abs(k - kpk) > 1) { sum = sum + @ref[k]; nsum++; }
                if (nsum == 0) nsum = 1;
                ref2[i] = (double)sum / nsum;
            }
            move_da_to_da(ref2, 3, @ref, 3, nbins - 6);
            xmedian = pctile(@ref, 3, ref2, nbins - 6, 50);

            for (int i = 0; i < 3; i++)
            {
                @ref[i] = @ref[3];
                @ref[nbins + 0 - i] = @ref[nbins - 3];
            }
            if (xmedian == 0.0) xmedian = 1.0;
            facmax = 30.0 / xmedian;
            for (int i = 0; i < nbins; i++)
            {
                double devid = @ref[i];
                if (devid == 0.0) devid = 1.0;
                double fac = xmedian / devid;
                fac = Math.Min(fac, facmax);
                for (int j = 0; j < jz; j++) s2_[j * S2Z + i] = fac * s2_[j * S2Z + i];
                psa[i] = db(psa[i]) + 25.0;
                @ref[i] = db(@ref[i]) + 25.0;
                birdie[i] = db(birdie[i]) + 25.0;
            }
        }

        void avesp2(double[] dat, int jza, int nadd, int mode, bool NFreeze, int MouseDF, int DFTolerance, double[] fzap)
        {
            double[] psa = new double[2048];
            double[] @ref = new double[558];
            double[] birdie = new double[558];
            double[] variance = new double[558];
            double[] s2_ = new double[324 * S2Z];
            int iz = 557;
            double df = DEC_SAMPLE_RATE / 2048.0;
            int nfft = nadd * 1024;
            int jz = jza / nfft;
            if (jz > 324) jz = 324;
            double[] x = new double[nfft];
            Complex[] c = new Complex[nfft];
            for (int j = 0; j < jz; j++)
            {
                int k = (j - 0) * nfft + 1;
                ps(dat, k, nfft, psa, x, c);
                for (int i = 0; i < iz; i++) s2_[j * S2Z + i] = psa[i];
            }
            flatten(s2_, 557, jz, psa, @ref, birdie, variance);

            for (int i = 0; i < 200; i++) fzap[i] = 0.0;
            int ia = (int)(300 / df);
            int ib = (int)(2700 / df);
            int n = 0;
            double fmouse = 0.0;
            if (mode == 7 || mode == 8 || mode == 9) fmouse = 1270.46 + MouseDF;
            if (mode == 6) fmouse = 1076.66 + MouseDF;
            for (int i = ia; i <= ib; i++)
            {
                if (birdie[i] - @ref[i] > 3.0)
                {
                    double f = i * df;
                    if (!NFreeze || Math.Abs(f - fmouse) > (double)DFTolerance)
                    {
                        if (n < 200 && variance[i - 1] < 2.5 && variance[i] < 2.5 && variance[i + 1] < 2.5)
                        {
                            fzap[n] = f;
                            n++;
                        }
                    }
                }
            }
        }

        void dtrim(int[] dat, int count)
        {
            double[] ssq = new double[1000];
            double sumsq = 0.0;
            int nz = (int)(count / 1000.0);
            int k = 0;
            int ix = 0;
            for (int i = 0; i < 1000; i++)
            {
                double sq = 0.0;
                for (int n = 0; n < nz; n++)
                {
                    double x = dat[k];
                    sq = sq + x * x;
                    k++;
                }
                ssq[i] = sq;
                sumsq = sumsq + sq;
            }
            double avesq = sumsq / 1000.0;
            int ichk = (int)(DEC_SAMPLE_RATE / nz);
            for (ix = ichk; ix >= 0; ix--)
            {
                if (ssq[ix] < (avesq / 3.0) || ssq[ix] > (3.0 * avesq)) goto c10;
            }
            ix = 0;
        c10:
            int ia = (ix + 1) * nz;
            if (ix == 0) ia = 0;
            if (ia > 0)
                for (int j = 0; j < ia; j++) dat[j] = 0;
        }

        // ---------------- testi ----------------
        static string Mid(string s, int pos, int n = -1)
        {
            if (pos < 0) pos = 0;
            if (pos > s.Length) return "";
            if (n < 0 || pos + n > s.Length) n = s.Length - pos;
            return s.Substring(pos, n);
        }

        static string RemBegEndWSpaces(string str) => str.Trim();

        static string RemWSpacesInside(string s)
        {
            for (int i = 0; i < s.Length; i++) s = s.Replace("  ", " ");
            return s;
        }

        static string FormatFoldMsg(string str)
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

        static string AlignMsgSpecWord(string msg, string word, ref bool f_align)
        {
            string s = "";
            int beg = 0;
            bool f_start_str = false;
            for (int i = 0; i < msg.Length; i++)
            {
                if (msg[i] != ' ' && !f_start_str)
                {
                    f_start_str = true;
                    beg = i;
                }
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

        static string FormatLongMsg(string msg, int max_count_msg)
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
