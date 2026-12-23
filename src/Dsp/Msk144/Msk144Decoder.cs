// YA-PING - porting in C# di decodermsk144.cpp, decodermsk40.cpp e delle parti di decoderms.cpp (SetDecode, StrtDecode)
// di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM.
// Licenza GNU GPL v3 o successiva.
// Decodifica del periodo intero (non in tempo reale) di MSK144 (77 bit, LDPC 128,90) e, con ShortMessages, dei
// messaggi brevi MSK40 "<CALL1 CALL2> R+06". Strumenti anti-disturbo IC8TEM: blanker 1-3 e ZAP delle portanti.
// La decodifica in tempo reale e' in Msk144Realtime.cs. Omessi: MSKMS, opdetmsk144 (solo clic del mouse), equalizzazione Rx, colori e segnali Qt.
using System;
using System.Collections.Generic;
using System.Numerics;
using static YAPING.Dsp.Msk144.MskMath;

namespace YAPING.Dsp.Msk144
{
    public sealed partial class Msk144Decoder : IMsDecoder
    {
        public MsMode Mode => MsMode.MSK144;
        public int SampleRate => 12000;

        /// <summary>«Sh» di MSHV: cerca anche i messaggi brevi MSK40 quando MSK144 non decodifica niente (di serie spento).</summary>
        public bool ShortMessages = false;
        /// <summary>«SWL» di MSHV: messaggi brevi degli altri QSO (con gli hash dei nominativi recenti; vale con ShortMessages).</summary>
        public bool Swl = false;
        /// <summary>NBMODES voce 9e: true = solo trame singole (niente somme di 2-3 trame). Di serie false come MSHV.</summary>
        public bool SingleFrames = false;

        const double DEC_SAMPLE_RATE = 12000.0;
        static readonly double pi = 4.0 * Math.Atan(1.0);
        static readonly double twopi = 8.0 * Math.Atan(1.0);

        readonly object sync = new object();
        readonly GenMsk TGenMsk = new GenMsk();

        // stato come DecoderMs
        int G_DfTolerance = 400;
        double G_RxFreq = 1500.0;      // MSHV: nrxfreq fisso a 1500; qui da MsDecodeOptions.RxFreq
        bool dfok_msk144 = true, dfok_msk40 = true;
        int s_msk_nb_mode = 0;
        bool s_msk_zap = false;
        string s_time = "000000";
        readonly bool ss_msk144ms = false;   // MSKMS (modo 12) omesso

        // MSK144
        readonly double[] pp_msk144 = new double[12], rcw_msk144 = new double[12];
        readonly int[] s_msk144_2s8 = new int[8];
        readonly Complex[] cb_msk144 = new Complex[42];
        double fs_msk144, dt_msk144;
        int ihlo_msk144, ihhi_msk144, illo_msk144, ilhi_msk144, i2000_msk144, i4000_msk144;
        int last_ntol_msk144 = -1;
        double last_df_msk144 = -1, last_rx_msk144 = -1;
        // MSK40
        readonly double[] pp_msk40 = new double[12], rcw_msk40 = new double[12];
        readonly int[] s_msk40_2s8r = new int[8];
        readonly Complex[] cbr_msk40 = new Complex[42];
        double fs_msk40, dt_msk40;
        int ihlo_msk40, ihhi_msk40, illo_msk40, ilhi_msk40, i2000_msk40, i4000_msk40;
        int last_ntol_msk40 = -1;
        double last_df_msk40 = -1, last_rx_msk40 = -1;

        // hash dei messaggi brevi
        const int RECENT_CALLS_COU = 6, HASH_CALLS_COUNT = 36;
        readonly int[] hash_msk40_hash = new int[HASH_CALLS_COUNT];
        readonly string[] hash_msk40_text = new string[HASH_CALLS_COUNT];
        readonly string[] recent_calls = new string[RECENT_CALLS_COU];
        string qsoMy = "", qsoHis = "";

        // tabelle e vettori grandi (una volta per istanza)
        int nfft0_msk144_2 = 0;
        double[] h_msk144_2;
        Complex[] cbig;
        double[] dat;

        readonly List<MsDecode> outList = new List<MsDecode>();

        public Msk144Decoder()
        {
            for (int i = 0; i < HASH_CALLS_COUNT; i++) { hash_msk40_hash[i] = -101; hash_msk40_text[i] = "FALSE"; }
            for (int i = 0; i < RECENT_CALLS_COU; i++) recent_calls[i] = "";
            first_msk144();
            first_msk40();
        }

        // ================================================================ ingresso
        public List<MsDecode> Decode(int[] samples, MsDecodeOptions o)
        {
            lock (sync)
            {
                outList.Clear();
                o = o ?? new MsDecodeOptions();
                ApplyOptions(o);
                SetDecode(samples, samples?.Length ?? 0);
                return new List<MsDecode>(outList);
            }
        }

        void ApplyOptions(MsDecodeOptions o)
        {
            G_DfTolerance = Math.Max(0, o.DfTolerance);
            G_RxFreq = Math.Min(2500.0, Math.Max(500.0, (double)o.RxFreq));
            s_msk_nb_mode = o.MskNoiseBlanker;
            s_msk_zap = o.MskZap;
            s_time = o.Time ?? "000000";
            // messaggi brevi del mio QSO: hash <MIO SUO> e <SUO MIO> (nbm_SetMsk40Qso di NBMODES)
            string my = ShortMessages ? (o.MyCall ?? "").Trim().ToUpperInvariant() : "";
            string his = ShortMessages ? (o.HisCall ?? "").Trim().ToUpperInvariant() : "";
            if (my != qsoMy || his != qsoHis)
            {
                qsoMy = my; qsoHis = his;
                bool qso = my.Length > 0 && his.Length > 0;
                hash_msk40_all_calls(0, qso ? my + " " + his : " ");
                hash_msk40_all_calls(1, qso ? his + " " + my : " ");
            }
        }

        // SetDecode + StrtDecode di decoderms.cpp (modo 0, periodo intero)
        void SetDecode(int[] raw, int count_q)
        {
            if (count_q < 1024) return;
            int s_static_dat_count = (int)Math.Min(30 * DEC_SAMPLE_RATE, count_q);
            if (dat == null || dat.Length < s_static_dat_count) dat = new double[(int)(30 * DEC_SAMPLE_RATE)];
            double sum = 0.0;
            for (int i = 0; i < s_static_dat_count; ++i) sum = sum + raw[i];
            int nave = (int)(sum / s_static_dat_count);
            sum = 0.0;
            for (int i = 0; i < s_static_dat_count; ++i)
            {
                dat[i] = (double)(raw[i] - nave) * 0.000390625;
                sum = sum + dat[i];
            }
            double ave = sum / s_static_dat_count;
            for (int j = 0; j < s_static_dat_count; ++j) dat[j] = dat[j] - ave;

            double sq = 0.0;
            for (int j = 0; j < s_static_dat_count; j++) sq = sq + dat[j] * dat[j];
            double avesq = sq / s_static_dat_count;
            if (avesq == 0.0) return;
            msk_144_40_decode(dat, s_static_dat_count, 0.0);
        }

        void msk_144_40_decode(double[] d, int npts_in, double s_istart)
        {
            int NMAX = (int)(30 * DEC_SAMPLE_RATE);
            int nmessages = 0;
            int npts = Math.Min(npts_in, NMAX);
            double dot = 0.0;
            for (int i = 0; i < npts; i++) dot += d[i] * d[i];
            double rms = Math.Sqrt(dot / (double)npts);
            if (rms == 0.0) rms = 1.0;
            for (int i = 0; i < npts; i++) d[i] = d[i] / (rms / 2.0);
            int n = (int)(Math.Log((double)npts) / Math.Log(2.0) + 1.0);
            int nfft = (int)Math.Min(Math.Pow(2, n), 1024.0 * 1024.0);
            if (cbig == null || cbig.Length != nfft) cbig = new Complex[nfft];
            analytic_msk144_2(d, npts, nfft, cbig, true);
            detectmsk144(cbig, npts, s_istart, ref nmessages);
            if (nmessages == 0 && ShortMessages) detectmsk40(cbig, npts, s_istart);
        }

        // ================================================================ segnale analitico + anti-disturbo IC8TEM
        void analytic_msk144_2(double[] d, int npts, int nfft, Complex[] c, bool fclean, MskNoise.ZapState zapState = null)
        {
            double fac = 2.0 / nfft;
            int nh = nfft / 2;
            double df = DEC_SAMPLE_RATE / nfft;
            if (nfft != nfft0_msk144_2)
            {
                h_msk144_2 = new double[nh + 1];
                double t = 1.0 / 2000.0, beta = 0.1;
                for (int i = 0; i < nh + 1; i++)
                {
                    double ff = (double)i * df;
                    double f = ff - 1500.0;
                    h_msk144_2[i] = 1.0;
                    if (Math.Abs(f) > (1.0 - beta) / (2.0 * t) && Math.Abs(f) <= (1.0 + beta) / (2.0 * t))
                        h_msk144_2[i] = h_msk144_2[i] * 0.5 * (1.0 + Math.Cos((pi * t / beta) * (Math.Abs(f) - (1.0 - beta) / (2.0 * t))));
                    else if (Math.Abs(f) > (1.0 + beta) / (2.0 * t)) h_msk144_2[i] = 0.0;
                }
                nfft0_msk144_2 = nfft;
            }
            for (int i = 0; i < npts; i++) c[i] = new Complex(fac * d[i], 0.0);

            int zap_nl = 0;
            double[] zap_lines = new double[64];
            if (fclean && npts > 0 && (s_msk_nb_mode == 2 || s_msk_zap))
            {
                double[] xr = new double[npts];
                Array.Copy(d, xr, npts);
                if (s_msk_nb_mode == 2)
                {
                    MskNoise.LpcBlank(xr, npts);
                    for (int i = 0; i < npts; i++) c[i] = new Complex(fac * xr[i], 0.0);
                }
                if (s_msk_zap) zap_nl = MskNoise.ZapFindLines(xr, npts, DEC_SAMPLE_RATE, zap_lines, zapState);
            }
            for (int j = npts; j < nfft; j++) c[j] = Complex.Zero;
            four2a_c2c(c, nfft, -1);
            if (zap_nl > 0) MskNoise.ZapApply(c, nfft, DEC_SAMPLE_RATE, zap_lines, zap_nl);
            for (int i = 0; i < nh + 1; i++) c[i] = Scale(c[i], h_msk144_2[i]);
            c[0] = Scale(c[0], 0.5);
            for (int y = nh + 1; y < nfft; y++) c[y] = Complex.Zero;
            four2a_c2c(c, nfft, 1);
            if (fclean && (s_msk_nb_mode == 1 || s_msk_nb_mode == 3) && npts > 0)
                MskNoise.BlankImpulses(c, npts, DEC_SAMPLE_RATE, 5.0, s_msk_nb_mode == 3);
        }

        // ================================================================ MSK144
        void first_msk144()
        {
            double[] cbi = new double[42], cbq = new double[42];
            fs_msk144 = DEC_SAMPLE_RATE;
            dt_msk144 = 1.0 / fs_msk144;
            for (int i = 0; i < 12; i++)
            {
                double angle = i * pi / 12.0;
                pp_msk144[i] = Math.Sin(angle);
                rcw_msk144[i] = (1.0 - Math.Cos(angle)) / 2.0;
            }
            for (int i = 0; i < 8; i++) s_msk144_2s8[i] = 2 * (ss_msk144ms ? MskTables.s8ms[i] : MskTables.s8[i]) - 1;
            mplay_da_da_i(cbq, 0, 6, pp_msk144, 6, s_msk144_2s8[0]);
            mplay_da_da_i(cbq, 6, 18, pp_msk144, 0, s_msk144_2s8[2]);
            mplay_da_da_i(cbq, 18, 30, pp_msk144, 0, s_msk144_2s8[4]);
            mplay_da_da_i(cbq, 30, 42, pp_msk144, 0, s_msk144_2s8[6]);
            mplay_da_da_i(cbi, 0, 12, pp_msk144, 0, s_msk144_2s8[1]);
            mplay_da_da_i(cbi, 12, 24, pp_msk144, 0, s_msk144_2s8[3]);
            mplay_da_da_i(cbi, 24, 36, pp_msk144, 0, s_msk144_2s8[5]);
            mplay_da_da_i(cbi, 36, 42, pp_msk144, 0, s_msk144_2s8[7]);
            for (int i = 0; i < 42; i++) cb_msk144[i] = new Complex(cbi[i], cbq[i]);
        }
        static void mplay_da_da_i(double[] a, int b_a, int e_a, double[] b, int b_b, int mp)
        {
            for (int i = 0; i < e_a - b_a; i++) a[i + b_a] = b[i + b_b] * mp;
        }
        // YA-PING, proposta 1 (WSJT-X 3.3, commit 591214b0, lib/msk_spectrum.f90): interpolazione parabolica del picco
        // solo dentro lo spettro e con curvatura valida; altrimenti 0 (nessuna correzione sotto il bin), mai NaN o Inf.
        static double PeakOffset(Complex[] s, int pk, int nfft)
        {
            if (pk <= 0 || pk >= nfft - 1) return 0.0;
            Complex cur = Scale(s[pk], 2.0) - s[pk - 1] - s[pk + 1];
            double scale = Math.Max(Cabs(s[pk - 1]), Math.Max(Cabs(s[pk]), Cabs(s[pk + 1])));
            if (!(scale > 0.0)) return 0.0;
            if (!(Cabs(cur) > 1.1920929e-7 * scale)) return 0.0;   // epsilon del real di Fortran
            double v = -CDiv(s[pk - 1] - s[pk + 1], cur).Real;
            return double.IsFinite(v) ? v : 0.0;
        }

        void dftool_msk144(int ntol, double nrxfreq, double df)
        {
            if (last_ntol_msk144 == ntol && last_df_msk144 == df && last_rx_msk144 == nrxfreq) return;
            last_rx_msk144 = nrxfreq;
            last_ntol_msk144 = ntol;
            last_df_msk144 = df;
            double nfhi = 2.0 * (nrxfreq + 500.0), nflo = 2.0 * (nrxfreq - 500.0);
            ihlo_msk144 = (int)((nfhi - 2.0 * ntol) / df);
            ihhi_msk144 = (int)((nfhi + 2.0 * ntol) / df);
            illo_msk144 = (int)((nflo - 2.0 * ntol) / df);
            ilhi_msk144 = (int)((nflo + 2.0 * ntol) / df);
            i2000_msk144 = (int)(nflo / df);
            i4000_msk144 = (int)(nfhi / df);
            // YA-PING: indici sicuri con RxFreq e tolleranza variabili (con 1500/400 non cambiano)
            ihlo_msk144 = Math.Max(1, ihlo_msk144); ihhi_msk144 = Math.Min(NFFT144 - 1, ihhi_msk144);
            illo_msk144 = Math.Max(1, illo_msk144); ilhi_msk144 = Math.Min(NFFT144 - 1, ilhi_msk144);
            dfok_msk144 = ihhi_msk144 > ihlo_msk144 && ilhi_msk144 > illo_msk144;
        }

        static double MskPingDuration(double[] detmet_dur, int istp_real, int il, double level, int nstepsize, int nspm, double dt)
        {
            double start_time = 0.0, end_time = 0.0;
            for (int i = il; i >= 0; i--)
            {
                if (detmet_dur[i] > level) start_time = (double)(i * nstepsize + nspm) * dt;
                else break;
            }
            for (int i = il; i < istp_real; i++)
            {
                if (detmet_dur[i] > level) end_time = (double)(i * nstepsize + nspm) * dt;
                else break;
            }
            return end_time - start_time;
        }

        static string str_round_20ms(double v)
        {
            v = v * 100.0;
            int val = 10 * (int)Math.Round(v, MidpointRounding.AwayFromZero);
            int k = val / 20;
            val = 20 * k;
            if (val < 72) val = 72;
            return val.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static void copy_dca_or_sum_max3dca(Complex[] a, int a_cou, Complex[] b, int b_beg, int c_beg = -1, int d_beg = -1)
        {
            int c1 = b_beg, c2 = c_beg, c3 = d_beg;
            for (int i = 0; i < a_cou; i++)
            {
                if (c_beg == -1 && d_beg == -1) a[i] = b[c1];
                else if (d_beg == -1) a[i] = b[c1] + b[c2];
                else a[i] = b[c1] + b[c2] + b[c3];
                c1++; c2++; c3++;
            }
        }

        void Emit(string[] list) => outList.Add(new MsDecode { Columns = list });

        // vettori di lavoro di detectmsk144 (per istanza)
        const int NSPM = 864, NPTS = 3 * NSPM, NFFT144 = 864, MAXSTEPS = 1700, MAXCAND = 16;
        readonly Complex[] d_cdat = new Complex[NPTS], d_cdat2 = new Complex[NPTS], d_c = new Complex[NSPM + 10];
        readonly Complex[] d_ctmp = new Complex[NFFT144], d_cc1 = new Complex[NPTS], d_cc2 = new Complex[NPTS];
        readonly Complex[] d_tshift = new Complex[NPTS + 100];
        readonly double[] d_detmet = new double[MAXSTEPS + 12], d_detmet2 = new double[MAXSTEPS + 12];
        readonly double[] d_detfer = new double[MAXSTEPS], d_tonespec = new double[NFFT144], d_dd = new double[NPTS];
        readonly int[] d_indices = new int[MAXSTEPS + 8];
        readonly double[] d_softbits = new double[144];

        void detectmsk144(Complex[] cbig, int n, double s_istart, ref int nmessages)
        {
            char ident = '*';
            string msgreceived = "";
            Complex[] cdat = d_cdat, cdat2 = d_cdat2, c = d_c, ctmp = d_ctmp, cc1 = d_cc1, cc2 = d_cc2;
            const int DO = 6;   // detmet(-2:...): indice 0 a DO
            double[] detmet = d_detmet, detmet2 = d_detmet2, detfer = d_detfer, tonespec = d_tonespec, dd = d_dd;
            int[] indices = d_indices;
            Array.Clear(detmet, 0, detmet.Length);
            Array.Clear(detmet2, 0, detmet2.Length);
            double[] times = new double[MAXCAND], ferrs = new double[MAXCAND], snrs = new double[MAXCAND];
            int[] ipeaks = new int[10];
            Complex[] bb = new Complex[6];
            Complex cfac, cca, ccb;
            double[] softbits = d_softbits;
            string[] allmessages = new string[20];
            int ntol = G_DfTolerance;
            double nrxfreq = G_RxFreq;

            double df = fs_msk144 / NFFT144;
            dftool_msk144(ntol, nrxfreq, df);
            if (!dfok_msk144) return;

            int istp_real = 0;
            int nstepsize = 216;
            int nstep = Math.Min(MAXSTEPS, (n - NPTS) / nstepsize); // YA-PING: mai oltre gli array (WSJT-X 3.3)
            for (int i = 0; i < MAXSTEPS; i++) detfer[i] = -999.99;

            for (int istp = 0; istp < nstep; ++istp)
            {
                double ferr = 0.0;
                int ns = nstepsize * istp;
                int ne = ns + NSPM;
                if (ne > n) break;
                Array.Copy(cbig, ns, ctmp, 0, NSPM);
                for (int i = 0; i < NFFT144; i++) ctmp[i] = Mul(ctmp[i], ctmp[i]);
                for (int i = 0; i < 12; i++) ctmp[i] = Scale(ctmp[i], rcw_msk144[i]);
                for (int i = 0; i < 12; i++) ctmp[NSPM - 12 + i] = Scale(ctmp[NSPM - 12 + i], rcw_msk144[11 - i]);
                four2a_c2c(ctmp, NFFT144, -1);
                for (int i = 0; i < NFFT144; i++) { double a = Cabs(ctmp[i]); tonespec[i] = a * a; }

                int ihpk = maxloc_da_beg_to_end(tonespec, ihlo_msk144, ihhi_msk144);
                double deltah = PeakOffset(ctmp, ihpk, NFFT144);
                double ah = tonespec[ihpk];
                double ahavp = 0.0;
                for (int i = ihlo_msk144; i < ihhi_msk144; i++) ahavp += tonespec[i];
                ahavp = (ahavp - ah) / (double)(ihhi_msk144 - ihlo_msk144);
                double trath = ah / (ahavp + 0.01);

                int ilpk = maxloc_da_end_to_beg(tonespec, illo_msk144, ilhi_msk144);
                double deltal = PeakOffset(ctmp, ilpk, NFFT144);
                double al = tonespec[ilpk];
                double alavp = 0.0;
                for (int i = illo_msk144; i < ilhi_msk144; i++) alavp += tonespec[i];
                alavp = (alavp - al) / (double)(ilhi_msk144 - illo_msk144);
                double tratl = al / (alavp + 0.01);

                double ferrh = ((double)ihpk + deltah - (double)i4000_msk144) * df / 2.0;
                double ferrl = ((double)ilpk + deltal - (double)i2000_msk144) * df / 2.0;
                if (ah >= al) ferr = ferrh; else ferr = ferrl;
                detmet[DO + istp] = Math.Max(ah, al);
                detmet2[DO + istp] = Math.Max(trath, tratl);
                detfer[istp] = ferr;
                istp_real++;
            }
            if (istp_real <= 0) return;
            indexx_msk(detmet, DO, istp_real - 1, indices);
            double xmed = detmet[DO + indices[istp_real / 4]];
            if (!(xmed >= 0.0)) return;   // NaN o negativo: niente da decodificare
            if (xmed == 0.0) xmed = 1.0;   // come MSHV

            double[] duration = new double[MAXCAND];
            double[] detmet_dur = new double[istp_real + 5];
            double[] detmet_dur2 = new double[istp_real + 5];
            for (int i = 0; i < istp_real; i++)
            {
                detmet[DO + i] = detmet[DO + i] / xmed;
                detmet_dur[i] = detmet[DO + i];
                detmet_dur2[i] = detmet2[DO + i];
            }

            int ndet = 0;
            for (int ip = 0; ip < MAXCAND; ip++)
            {
                int il = maxloc_da_beg_to_end(detmet, 0, istp_real, DO);
                if (detmet[DO + il] < 3.5) break;
                if (Math.Abs(detfer[il]) <= (double)ntol)
                {
                    times[ndet] = (double)(il * nstepsize + NSPM / 2) * dt_msk144;
                    ferrs[ndet] = detfer[il];
                    snrs[ndet] = 12.0 * Math.Log10(detmet[DO + il]) / 2.0 - 9.0;
                    duration[ndet] = MskPingDuration(detmet_dur, istp_real, il, 3.5, nstepsize, NSPM / 2, dt_msk144);
                    ndet++;
                }
                detmet[DO + il] = 0.0;
            }
            if (ndet < 3)
            {
                for (int ip = 0; ip < MAXCAND - ndet; ip++)
                {
                    int il = maxloc_da_beg_to_end(detmet2, 0, istp_real, DO);
                    if (detmet2[DO + il] < 12.0) break;
                    if (Math.Abs(detfer[il]) <= (double)ntol)
                    {
                        times[ndet] = (double)(il * nstepsize + NSPM / 2) * dt_msk144;
                        ferrs[ndet] = detfer[il];
                        snrs[ndet] = 12.0 * Math.Log10(detmet2[DO + il]) / 2.0 - 9.0;
                        duration[ndet] = MskPingDuration(detmet_dur2, istp_real, il, 12.0, nstepsize, NSPM / 2, dt_msk144);
                        ndet++;
                    }
                    detmet2[DO + il] = 0.0;
                }
            }
            if (ndet > 0) indexx_msk(times, 0, ndet - 1, indices);

            for (int iip = 0; iip < ndet; iip++)
            {
                int ip = indices[iip];
                int imid = (int)(times[ip] * fs_msk144);
                if (imid < NPTS / 2) imid = NPTS / 2;
                if (imid > n - NPTS / 2) imid = n - NPTS / 2;
                double t0 = times[ip] + dt_msk144 * s_istart;
                Array.Copy(cbig, imid - NPTS / 2, cdat, 0, NPTS);
                double ferr = ferrs[ip];
                double nsnr = 2.0 * (int)(snrs[ip] / 2.0);
                if (nsnr < -4.0) nsnr = -4.0;
                if (nsnr > 24.0) nsnr = 24.0;
                double p_duration = duration[ip];

                tweak1(cdat, NPTS, -(nrxfreq + ferr), cdat, DEC_SAMPLE_RATE);

                Array.Clear(cc1, 0, NPTS);
                Array.Clear(cc2, 0, NPTS);
                for (int i = 0; i < NPTS - (56 * 6 + 42); i++)
                {
                    cc1[i] = sum_dca_mplay_conj_dca(cdat, i, i + 42, cb_msk144);
                    cc2[i] = sum_dca_mplay_conj_dca(cdat, i + 56 * 6, i + 56 * 6 + 42, cb_msk144);
                }
                for (int i = 0; i < NPTS; i++) dd[i] = Cabs(cc1[i]) * Cabs(cc2[i]);

                for (int ipk = 0; ipk < 6; ipk++)
                {
                    int ic2 = maxloc_da_beg_to_end(dd, 0, NPTS);
                    ipeaks[ipk] = ic2;
                    int z0 = Math.Max(0, ic2 - 7), z1 = Math.Min(NPTS - 56 * 6 - 42, ic2 + 7);
                    for (int i = z0; i < z1; i++) dd[i] = 0.0;
                }

                for (int ipk = 0; ipk < 6; ipk++)
                {
                    int ic0 = ipeaks[ipk];
                    for (int i = 0; i < 6; i++)
                    {
                        int cd_b = ic0 + i;
                        Complex sum_1 = Complex.Zero;
                        int b_c = cd_b;
                        int xend = (ic0 + 11 + NSPM < NPTS) ? cd_b + 6 + NSPM : NPTS;
                        for (int x = cd_b + 6; x < xend; x += 6)
                        {
                            Complex ss = MulConj(cdat[x], cdat[b_c]);
                            sum_1 += Mul(ss, ss);
                            b_c += 6;
                        }
                        bb[i] = sum_1;
                    }
                    int ibb = maxloc_absdca_beg_to_end(bb, 0, 6);
                    if (ibb <= 2) ibb = ibb - 1;
                    if (ibb > 2) ibb = ibb - 7;

                    for (int id = 0; id < 3; id++)
                    {
                        int isd = 0;
                        if (id == 1) isd = -1;
                        if (id == 2) isd = 1;
                        int ic = ic0 + ibb + isd;
                        if (ic < 0) ic = ic + NSPM;
                        double ferr2;
                        cca = sum_dca_mplay_conj_dca(cdat, ic, ic + 42, cb_msk144);
                        if (ic + 56 * 6 + 42 < NPTS)
                        {
                            ccb = sum_dca_mplay_conj_dca(cdat, ic + 56 * 6, ic + 56 * 6 + 42, cb_msk144);
                            cfac = MulConj(ccb, cca);
                            ferr2 = Math.Atan2(cfac.Imaginary, cfac.Real) / (twopi * 56 * 6 * dt_msk144);
                        }
                        else
                        {
                            ccb = sum_dca_mplay_conj_dca(cdat, ic - 88 * 6, ic - 88 * 6 + 42, cb_msk144);
                            cfac = MulConj(ccb, cca);
                            ferr2 = Math.Atan2(cfac.Imaginary, cfac.Real) / (twopi * 88 * 6 * dt_msk144);
                        }
                        double fest = (int)(nrxfreq + ferr + ferr2);

                        for (int idf = 0; idf < 5; idf++)
                        {
                            double deltaf;
                            if (idf == 0) deltaf = 0.0;
                            else if (idf % 2 == 0) deltaf = idf;
                            else deltaf = -(idf + 1.0);
                            tweak1(cdat, NPTS, -(ferr2 + deltaf), cdat2, DEC_SAMPLE_RATE);
                            cshift1(cdat2, NPTS, ic - NSPM, d_tshift);

                            for (int iav = 0; iav < 8; iav++)
                            {
                                if (iav >= 5 && SingleFrames) break;
                                if (iav == 0) copy_dca_or_sum_max3dca(c, NSPM, cdat2, NSPM);
                                else if (iav == 1) { copy_dca_or_sum_max3dca(c, NSPM, cdat2, NSPM - 432); cshift1(c, NSPM, -432, d_tshift); }
                                else if (iav == 2) { copy_dca_or_sum_max3dca(c, NSPM, cdat2, 2 * NSPM - 432); cshift1(c, NSPM, -432, d_tshift); }
                                else if (iav == 3) copy_dca_or_sum_max3dca(c, NSPM, cdat2, 0);
                                else if (iav == 4) copy_dca_or_sum_max3dca(c, NSPM, cdat2, 2 * NSPM);
                                else if (iav == 5) copy_dca_or_sum_max3dca(c, NSPM, cdat2, 0, NSPM);
                                else if (iav == 6) copy_dca_or_sum_max3dca(c, NSPM, cdat2, NSPM, 2 * NSPM);
                                else if (iav == 7) copy_dca_or_sum_max3dca(c, NSPM, cdat2, 0, NSPM, 2 * NSPM);

                                int nsuccess = msk144decodeframe(c, softbits, ref msgreceived, ref ident);
                                if (nsuccess > 0)
                                {
                                    int ndupe = 0;
                                    for (int im = 0; im < nmessages; im++) if (allmessages[im] == msgreceived) ndupe = 1;
                                    msk144signalquality(c, softbits, msgreceived, out int ncorrected, out double eyeopening);
                                    if (ndupe == 0 && nmessages < 20)
                                    {
                                        allmessages[nmessages] = msgreceived;
                                        int df_hv = (int)(fest - nrxfreq);
                                        string[] list =
                                        {
                                            s_time, F1(t0), str_round_20ms(p_duration), ((int)nsnr).ToString(), "", df_hv.ToString(),
                                            msgreceived, (iav + 1).ToString(), ncorrected.ToString(), F1(eyeopening),
                                            ident + " " + ((int)fest).ToString()
                                        };
                                        Emit(list);
                                        nmessages++;
                                    }
                                    goto c999;
                                }
                            }
                        }
                    }
                }
                msgreceived = "";
            c999:
                if (nmessages >= 3) return;
            }
        }

        // ritorna nsuccess
        int msk144decodeframe(Complex[] c, double[] softbits, ref string msgreceived, ref char ident)
        {
            Complex cca = sum_dca_mplay_conj_dca(c, 0, 42, cb_msk144);
            Complex ccb = sum_dca_mplay_conj_dca(c, 56 * 6, 56 * 6 + 42, cb_msk144);
            Complex s = cca + ccb;
            double phase0 = Math.Atan2(s.Imaginary, s.Real);
            return msk144decodeframe_p(c, softbits, ref msgreceived, ref ident, phase0);
        }

        readonly int[] f_hardbits = new int[144];
        readonly double[] f_llr = new double[128];
        readonly bool[] f_decoded77 = new bool[120];

        int msk144decodeframe_p(Complex[] c, double[] softbits, ref string msgreceived, ref char ident, double phase0)
        {
            int nsuccess = 0;
            int[] hardbits = f_hardbits;
            double[] llr = f_llr;
            Complex cfac = new Complex(Math.Cos(phase0), Math.Sin(phase0));
            for (int i = 0; i < NSPM; i++) c[i] = MulConj(c[i], cfac);

            softbits[0] = 0.0;
            softbits[1] = 0.0;
            for (int i = 0; i < 6; i++)
            {
                softbits[0] += c[i].Imaginary * pp_msk144[i + 6];
                softbits[0] += c[i + (NSPM - 5 - 1)].Imaginary * pp_msk144[i];
            }
            for (int i = 0; i < 12; i++) softbits[1] += c[i].Real * pp_msk144[i];
            Array.Clear(hardbits, 0, 144);
            for (int i = 1; i < 72; i++)
            {
                double sum01 = 0.0;
                for (int j = 0; j < 12; j++) sum01 += c[(i * 12 - 6) + j].Imaginary * pp_msk144[j];
                softbits[2 * i] = sum01;
                sum01 = 0.0;
                for (int j = 0; j < 12; j++) sum01 += c[(6 + i * 12 - 6) + j].Real * pp_msk144[j];
                softbits[2 * i + 1] = sum01;
                if (softbits[2 * i] >= 0.0) hardbits[2 * i] = 1;
                if (softbits[2 * i + 1] >= 0.0) hardbits[2 * i + 1] = 1;
            }
            if (softbits[0] >= 0.0) hardbits[0] = 1;
            if (softbits[1] >= 0.0) hardbits[1] = 1;
            int nbadsync1 = 0, nbadsync2 = 0;
            for (int i = 0; i < 8; i++)
            {
                nbadsync1 += (2 * hardbits[i] - 1) * s_msk144_2s8[i];
                nbadsync2 += (2 * hardbits[i + 57 - 1] - 1) * s_msk144_2s8[i];
            }
            nbadsync1 = (8 - nbadsync1) / 2;
            nbadsync2 = (8 - nbadsync2) / 2;
            if (nbadsync1 + nbadsync2 > 4) return 0;

            double sav = 0.0, s2av = 0.0;
            for (int i = 0; i < 144; i++) { sav += softbits[i]; s2av += softbits[i] * softbits[i]; }
            sav = sav / 144.0;
            s2av = s2av / 144.0;
            double ssig = Math.Sqrt(s2av - (sav * sav));
            if (ssig == 0.0) ssig = 1.0;
            for (int i = 0; i < 144; i++) softbits[i] = softbits[i] / ssig;
            double sigma = 0.60;
            for (int i = 0; i < 48; i++) llr[i] = 2.0 * softbits[8 + i] / (sigma * sigma);
            for (int i = 0; i < 80; i++) llr[48 + i] = 2.0 * softbits[64 + i] / (sigma * sigma);
            int max_iterations = 10;

            bool[] decoded77 = f_decoded77;
            int nharderror = MskLdpc.bpdecode128_90(llr, max_iterations, decoded77);
            if (nharderror >= 0 && nharderror < 18)
            {
                ident = '*';
                nsuccess = 1;
                int n3 = 4 * (decoded77[71] ? 1 : 0) + 2 * (decoded77[72] ? 1 : 0) + (decoded77[73] ? 1 : 0);
                int i3 = 4 * (decoded77[74] ? 1 : 0) + 2 * (decoded77[75] ? 1 : 0) + (decoded77[76] ? 1 : 0);
                if ((i3 == 0 && (n3 == 1 || n3 == 3 || n3 == 4 || n3 > 5)) || i3 == 3 || i3 > 5) nsuccess = 0;
                else
                {
                    msgreceived = TGenMsk.TPackUnpackMsg77.unpack77(decoded77, out bool unpk77_success);
                    if (!unpk77_success) nsuccess = 0;
                    else
                    {
                        string c1 = TGenMsk.TPackUnpackMsg77.c1_rx_calls, c2 = TGenMsk.TPackUnpackMsg77.c2_rx_calls;
                        // s_fopen falso (decodifica dal vivo): nominativi recenti per gli hash SWL di MSK40
                        if (c1.Length > 0 && PackUnpack77.Mid(c1, 0, 2) != "CQ" && PackUnpack77.Mid(c1, 0, 2) != "73") update_recent_calls(c1);
                        if (c2.Length > 0 && PackUnpack77.Mid(c2, 0, 2) != "CQ" && PackUnpack77.Mid(c2, 0, 2) != "73") update_recent_calls(c2);
                    }
                }
            }
            return nsuccess;
        }

        // bit corretti e apertura dell'occhio (msk144signalquality senza l'addestramento dell'equalizzatore, che
        // nella decodifica del periodo non cambia le righe)
        readonly int[] q_i4tone = new int[234], q_hardbits = new int[144], q_msgbits = new int[144];
        readonly char[] q_cmsg = new char[55];

        void msk144signalquality(Complex[] cframe, double[] softbits, string msg, out int nbiterrors, out double eyeopening)
        {
            int[] hardbits = q_hardbits, i4tone = q_i4tone, msgbits = q_msgbits;
            int NSYM = 144;
            if (msg.Length > 0 && msg[0] == '<')
            {
                int next_ = msg.IndexOf('>');
                if (PackUnpack77.Mid(msg, 0, next_ + 1).Contains(' ')) NSYM = 40;
            }
            for (int i = 0; i < NSYM; i++)
            {
                if (NSYM == 40) hardbits[i] = softbits[i] > 0.0 ? 0 : 1;
                else hardbits[i] = softbits[i] > 0.0 ? 1 : 0;
            }
            char[] c_msg = q_cmsg;
            for (int i = 0; i < 55; i++) c_msg[i] = i < msg.Length ? msg[i] : ' ';
            TGenMsk.genmsk(c_msg, i4tone, 0);

            for (int i = 0; i < NSYM; i++) msgbits[i] = 0;
            for (int i = 0; i < NSYM - 1; i++)
            {
                if (i4tone[i] == 0)
                {
                    if ((i + 1) % 2 == 1) msgbits[i + 1] = msgbits[i];
                    else msgbits[i + 1] = (msgbits[i] + 1) % 2;
                }
                else
                {
                    if ((i + 1) % 2 == 1) msgbits[i + 1] = (msgbits[i] + 1) % 2;
                    else msgbits[i + 1] = msgbits[i];
                }
            }
            double eyetop = 1.0, eyebot = -1.0;
            nbiterrors = 0;
            for (int i = 0; i < NSYM; i++)
            {
                int k = NSYM == 40 ? 0 : 1;
                if (msgbits[i] == k) { if (softbits[i] < eyetop) eyetop = softbits[i]; }
                else { if (softbits[i] > eyebot) eyebot = softbits[i]; }
                if (hardbits[i] != msgbits[i]) nbiterrors++;
            }
            eyeopening = eyetop - eyebot;
        }

        // ================================================================ hash dei messaggi brevi
        void hash_msk40_all_calls(int id, string calls)
        {
            string[] list = calls.Split(' ');
            if (list.Length < 2) return;
            if (list[0].Length == 0 || list[1].Length == 0) { hash_msk40_hash[id] = -101; hash_msk40_text[id] = "FALSE"; }
            else { hash_msk40_hash[id] = GenMsk.hash_msk40(calls); hash_msk40_text[id] = calls; }
        }
        void hash_msk40_swl()
        {
            int c = 6;
            for (int i = 0; i < RECENT_CALLS_COU; i++)
                for (int j = i + 1; j < RECENT_CALLS_COU; j++)
                    if (recent_calls[i].Length > 0 && recent_calls[j].Length > 0)
                    {
                        hash_msk40_all_calls(c, recent_calls[i] + " " + recent_calls[j]); c++;
                        hash_msk40_all_calls(c, recent_calls[j] + " " + recent_calls[i]); c++;
                    }
        }
        void update_recent_calls(string call)
        {
            for (int i = 0; i < RECENT_CALLS_COU; i++) if (recent_calls[i] == call) return;
            for (int i = RECENT_CALLS_COU - 2; i >= 0; i--) recent_calls[i + 1] = recent_calls[i];
            recent_calls[0] = call;
            hash_msk40_swl();
        }
        bool check_hash_msk40(int hash_in, int rpt, ref string msg)
        {
            for (int i = 0; i < 6; i++)
                if (hash_in == hash_msk40_hash[i]) { msg = "<" + hash_msk40_text[i] + "> " + MskTables.rpt_msk40[rpt]; return true; }
            return false;
        }
        bool check_hash_msk40_swl(int hash_in, int rpt, ref string msg)
        {
            for (int i = 6; i < HASH_CALLS_COUNT; i++)
                if (hash_in == hash_msk40_hash[i]) { msg = "<" + hash_msk40_text[i] + "> " + MskTables.rpt_msk40[rpt]; return true; }
            return false;
        }

        // ================================================================ MSK40
        void first_msk40()
        {
            double[] cbi = new double[42], cbq = new double[42];
            fs_msk40 = DEC_SAMPLE_RATE;
            dt_msk40 = 1.0 / fs_msk40;
            for (int i = 0; i < 12; i++)
            {
                double angle = i * pi / 12.0;
                pp_msk40[i] = Math.Sin(angle);
                rcw_msk40[i] = (1.0 - Math.Cos(angle)) / 2.0;
            }
            for (int i = 0; i < 8; i++) s_msk40_2s8r[i] = 2 * MskTables.s8r[i] - 1;
            mplay_da_da_i(cbq, 0, 6, pp_msk40, 6, s_msk40_2s8r[0]);
            mplay_da_da_i(cbq, 6, 18, pp_msk40, 0, s_msk40_2s8r[2]);
            mplay_da_da_i(cbq, 18, 30, pp_msk40, 0, s_msk40_2s8r[4]);
            mplay_da_da_i(cbq, 30, 42, pp_msk40, 0, s_msk40_2s8r[6]);
            mplay_da_da_i(cbi, 0, 12, pp_msk40, 0, s_msk40_2s8r[1]);
            mplay_da_da_i(cbi, 12, 24, pp_msk40, 0, s_msk40_2s8r[3]);
            mplay_da_da_i(cbi, 24, 36, pp_msk40, 0, s_msk40_2s8r[5]);
            mplay_da_da_i(cbi, 36, 42, pp_msk40, 0, s_msk40_2s8r[7]);
            for (int i = 0; i < 42; i++) cbr_msk40[i] = new Complex(cbi[i], cbq[i]);
        }
        void dftool_msk40(int ntol, double nrxfreq, double df)
        {
            if (last_ntol_msk40 == ntol && last_df_msk40 == df && last_rx_msk40 == nrxfreq) return;
            last_rx_msk40 = nrxfreq;
            last_ntol_msk40 = ntol;
            last_df_msk40 = df;
            double nfhi = 2.0 * (nrxfreq + 500.0), nflo = 2.0 * (nrxfreq - 500.0);
            ihlo_msk40 = (int)((nfhi - 2.0 * ntol) / df);
            ihhi_msk40 = (int)((nfhi + 2.0 * ntol) / df);
            illo_msk40 = (int)((nflo - 2.0 * ntol) / df);
            ilhi_msk40 = (int)((nflo + 2.0 * ntol) / df);
            i2000_msk40 = (int)(nflo / df);
            i4000_msk40 = (int)(nfhi / df);
            // YA-PING: indici sicuri con RxFreq e tolleranza variabili (con 1500/400 non cambiano)
            ihlo_msk40 = Math.Max(1, ihlo_msk40); ihhi_msk40 = Math.Min(720 - 1, ihhi_msk40);
            illo_msk40 = Math.Max(1, illo_msk40); ilhi_msk40 = Math.Min(720 - 1, ilhi_msk40);
            dfok_msk40 = ihhi_msk40 > ihlo_msk40 && ilhi_msk40 > illo_msk40;
        }

        void detectmsk40(Complex[] cbig, int n, double s_istart)
        {
            char ident = '#';
            string msgreceived = "";
            const int MAXCAND40 = 15, NSPM40 = 240, NPTS40 = 3 * NSPM40, NFFT40 = 720, MAXSTEPS40 = 7500;
            Complex[] cdat = new Complex[NPTS40], cdat2 = new Complex[NPTS40], c = new Complex[NSPM40 + 10];
            Complex[] ctmp = new Complex[NFFT40], tsh = new Complex[NPTS40 + 100];
            const int DO1 = 10, DO2 = 6;
            double[] detmet = new double[MAXSTEPS40 + 20], detmet2 = new double[MAXSTEPS40 + 12];
            double[] detfer = new double[MAXSTEPS40];
            int[] indices = new int[MAXSTEPS40 + 8];
            double[] tonespec = new double[NFFT40], times = new double[MAXCAND40], ferrs = new double[MAXCAND40], snrs = new double[MAXCAND40];
            Complex[] ccr1 = new Complex[NPTS40], ccr2 = new Complex[NPTS40];
            double[] ddr = new double[NPTS40];
            int[] ipeaks = new int[10];
            Complex[] bb = new Complex[6];
            Complex cfac, cca, ccb;
            double[] softbits = new double[40];
            int ntol = G_DfTolerance;
            double nrxfreq = G_RxFreq;
            double df = fs_msk40 / NFFT40;
            dftool_msk40(ntol, nrxfreq, df);
            if (!dfok_msk40) return;

            int istp_real = 0, nstepsize = 60;
            int nstep = Math.Min(MAXSTEPS40, (n - NPTS40) / nstepsize); // YA-PING: mai oltre gli array (WSJT-X 3.3)
            for (int i = 0; i < MAXSTEPS40; i++) detfer[i] = -999.99;
            for (int istp = 0; istp < nstep; ++istp)
            {
                int ns = nstepsize * istp, ne = ns + NPTS40;
                if (ne > n) break;
                Array.Copy(cbig, ns, ctmp, 0, NPTS40);
                for (int i = 0; i < NFFT40; i++) ctmp[i] = Mul(ctmp[i], ctmp[i]);
                for (int i = 0; i < 12; i++) ctmp[i] = Scale(ctmp[i], rcw_msk40[i]);
                for (int i = 0; i < 12; i++) ctmp[NPTS40 - 12 + i] = Scale(ctmp[NPTS40 - 12 + i], rcw_msk40[11 - i]);
                four2a_c2c(ctmp, NFFT40, -1);
                for (int i = 0; i < NFFT40; i++) { double a = Cabs(ctmp[i]); tonespec[i] = a * a; }
                int ihpk = maxloc_da_beg_to_end(tonespec, ihlo_msk40, ihhi_msk40);
                double deltah = PeakOffset(ctmp, ihpk, NFFT40);
                double ah = tonespec[ihpk], ahavp = 0.0;
                for (int i = ihlo_msk40; i < ihhi_msk40; i++) ahavp += tonespec[i];
                ahavp = (ahavp - ah) / (double)(ihhi_msk40 - ihlo_msk40);
                double trath = ah / (ahavp + 0.01);
                int ilpk = maxloc_da_end_to_beg(tonespec, illo_msk40, ilhi_msk40);
                double deltal = PeakOffset(ctmp, ilpk, NFFT40);
                double al = tonespec[ilpk], alavp = 0.0;
                for (int i = illo_msk40; i < ilhi_msk40; i++) alavp += tonespec[i];
                alavp = (alavp - al) / (double)(ilhi_msk40 - illo_msk40);
                double tratl = al / (alavp + 0.01);
                double ferrh = ((double)ihpk + deltah - (double)i4000_msk40) * df / 2.0;
                double ferrl = ((double)ilpk + deltal - (double)i2000_msk40) * df / 2.0;
                double ferr = ah >= al ? ferrh : ferrl;
                detmet[DO1 + istp] = Math.Max(ah, al);
                detmet2[DO2 + istp] = Math.Max(trath, tratl);
                detfer[istp] = ferr;
                istp_real++;
            }
            if (istp_real <= 0) return;
            indexx_msk(detmet, DO1, istp_real - 1, indices);
            double xmed = detmet[DO1 + indices[istp_real / 4]];
            if (!(xmed >= 0.0)) return;   // NaN o negativo: niente da decodificare
            if (xmed == 0.0) xmed = 1.0;   // come MSHV
            for (int i = 0; i < istp_real; i++) detmet[DO1 + i] = detmet[DO1 + i] / xmed;

            int ndet = 0;
            for (int ip = 0; ip < MAXCAND40; ip++)
            {
                int il = maxloc_da_beg_to_end(detmet, 0, istp_real, DO1);
                if (detmet[DO1 + il] < 4.1) break;
                if (Math.Abs(detfer[il]) <= (double)ntol)
                {
                    times[ndet] = (double)(il * nstepsize + NPTS40 / 2.0) * dt_msk40;
                    ferrs[ndet] = detfer[il];
                    snrs[ndet] = 12.0 * Math.Log10(detmet[DO1 + il] - 1.0) / 2.0 - 8.0;
                    ndet++;
                }
                detmet[DO1 + il] = 0.0;
            }
            if (ndet < 3)
            {
                for (int ip = 0; ip < MAXCAND40 - ndet; ip++)
                {
                    int il = maxloc_da_beg_to_end(detmet2, 0, istp_real, DO2);
                    if (detmet2[DO2 + il] < 20.0) break;
                    if (Math.Abs(detfer[il]) <= (double)ntol)
                    {
                        times[ndet] = (double)(il * nstepsize + NSPM40 / 2) * dt_msk40;
                        ferrs[ndet] = detfer[il];
                        snrs[ndet] = 12.0 * Math.Log10(detmet2[DO2 + il]) / 2.0 - 9.0;
                        ndet++;
                    }
                    for (int i = il - 1; i < il + 2; i++) detmet2[DO2 + i] = 0.0;
                }
            }
            if (ndet > 0) indexx_msk(times, 0, ndet - 1, indices);

            for (int iip = 0; iip < ndet; iip++)
            {
                int ip = indices[iip];
                int imid = (int)(times[ip] * fs_msk40);
                if (imid < NPTS40 / 2) imid = NPTS40 / 2;
                if (imid > n - NPTS40 / 2) imid = n - NPTS40 / 2;
                double t0 = times[ip] + dt_msk40 * s_istart;
                Array.Copy(cbig, imid - NPTS40 / 2, cdat, 0, NPTS40);
                double ferr = ferrs[ip];
                double xsnr = snrs[ip];
                double nsnr = (int)snrs[ip];
                if (nsnr < -5.0) nsnr = -5.0;
                if (nsnr > 25.0) nsnr = 25.0;
                tweak1(cdat, NPTS40, -(nrxfreq + ferr), cdat, DEC_SAMPLE_RATE);
                Array.Clear(ccr1, 0, NPTS40);
                Array.Clear(ccr2, 0, NPTS40);
                for (int i = 0; i < NPTS40 - (40 * 6 + 41); i++)
                {
                    ccr1[i] = sum_dca_mplay_conj_dca(cdat, i, i + 42, cbr_msk40);
                    ccr2[i] = sum_dca_mplay_conj_dca(cdat, i + 40 * 6, i + 40 * 6 + 42, cbr_msk40);
                }
                for (int i = 0; i < NPTS40; i++) ddr[i] = Cabs(ccr1[i]) * Cabs(ccr2[i]);
                for (int ipk = 0; ipk < 6; ipk++)
                {
                    int ic1 = maxloc_da_beg_to_end(ddr, 0, NPTS40);
                    ipeaks[ipk] = ic1;
                    int z0 = Math.Max(0, ic1 - 7), z1 = Math.Min(NPTS40 - 40 * 6 - 42, ic1 + 7);
                    for (int i = z0; i < z1; i++) ddr[i] = 0.0;
                }
                for (int ipk = 0; ipk < 4; ipk++)
                {
                    int ic0 = ipeaks[ipk];
                    for (int i = 0; i < 6; i++)
                    {
                        int cd_b = ic0 + i, b_c = cd_b;
                        Complex sum_1 = Complex.Zero;
                        int xend = (ic0 + 11 + NSPM40 < NPTS40) ? cd_b + 6 + NSPM40 : NPTS40;
                        for (int x = cd_b + 6; x < xend; x += 6)
                        {
                            Complex ss = MulConj(cdat[x], cdat[b_c]);
                            sum_1 += Mul(ss, ss);
                            b_c += 6;
                        }
                        bb[i] = sum_1;
                    }
                    int ibb = maxloc_absdca_beg_to_end(bb, 0, 6);
                    if (ibb <= 2) ibb = ibb - 1;
                    if (ibb > 2) ibb = ibb - 7;
                    for (int id = 0; id < 3; id++)
                    {
                        int isd = id == 1 ? -1 : id == 2 ? 1 : 0;
                        int ic = ic0 + ibb + isd;
                        if (ic < 0) ic = ic + NSPM40;
                        double ferr2;
                        cca = sum_dca_mplay_conj_dca(cdat, ic, ic + 42, cbr_msk40);
                        if (ic + 40 * 6 + 42 < NPTS40) ccb = sum_dca_mplay_conj_dca(cdat, ic + 40 * 6, ic + 40 * 6 + 42, cbr_msk40);
                        else ccb = sum_dca_mplay_conj_dca(cdat, ic - 40 * 6, ic - 40 * 6 + 42, cbr_msk40);
                        cfac = MulConj(ccb, cca);
                        ferr2 = Math.Atan2(cfac.Imaginary, cfac.Real) / (twopi * 40 * 6 * dt_msk40);
                        for (int idf = 0; idf < 3; idf++)
                        {
                            double deltaf;
                            if (idf == 0) deltaf = 0.0;
                            else if (idf % 2 == 0) deltaf = 2.5 * idf;
                            else deltaf = -2.5 * (idf + 1.0);
                            tweak1(cdat, NPTS40, -(ferr2 + deltaf), cdat2, DEC_SAMPLE_RATE);
                            cshift1(cdat2, NPTS40, ic - NSPM40, tsh);
                            for (int iav = 0; iav < 4; iav++)
                            {
                                if (iav >= 1 && SingleFrames) break;
                                if (iav == 0) copy_dca_or_sum_max3dca(c, NSPM40, cdat2, NSPM40);
                                else if (iav == 1) copy_dca_or_sum_max3dca(c, NSPM40, cdat2, 0, NSPM40);
                                else if (iav == 2) copy_dca_or_sum_max3dca(c, NSPM40, cdat2, NSPM40, 2 * NSPM40);
                                else if (iav == 3) copy_dca_or_sum_max3dca(c, NSPM40, cdat2, 0, NSPM40, 2 * NSPM40);
                                int nsuccess = msk40decodeframe(c, softbits, xsnr, ref msgreceived, ref ident);
                                if (nsuccess > 0)
                                {
                                    double fest = (int)(nrxfreq + ferr + ferr2 + deltaf);
                                    int df_hv = (int)(fest - nrxfreq);
                                    msk144signalquality(c, softbits, msgreceived, out int ncorrected, out double eyeopening);
                                    msgreceived = PackUnpack77.Trimmed(msgreceived);
                                    string[] list =
                                    {
                                        s_time, F1(t0), "", ((int)nsnr).ToString(), "", df_hv.ToString(), msgreceived,
                                        (iav + 1).ToString(), ncorrected.ToString(), F1(eyeopening), ident + " " + ((int)fest).ToString()
                                    };
                                    Emit(list);
                                    return;
                                }
                            }
                        }
                    }
                }
            }
        }

        int msk40decodeframe(Complex[] c, double[] softbits, double xsnr, ref string msgreceived, ref char ident)
        {
            Complex cca = sum_dca_mplay_conj_dca(c, 0, 42, cbr_msk40);
            double phase0 = Math.Atan2(cca.Imaginary, cca.Real);
            for (int ipha = 0; ipha < 3; ipha++)
            {
                if (ipha == 1) phase0 = phase0 - 30.0 * pi / 180.0;
                if (ipha == 2) phase0 = phase0 + 30.0 * pi / 180.0;
                int nsuccess = msk40decodeframe_p(c, softbits, xsnr, ref msgreceived, ref ident, phase0);
                if (nsuccess > 0) return nsuccess;
            }
            return 0;
        }

        int msk40decodeframe_p(Complex[] c, double[] softbits, double xsnr, ref string msgreceived, ref char ident, double phase0)
        {
            const int NSPM40 = 240;
            int nsuccess = 0;
            int[] hardbits = new int[40];
            double[] llr = new double[32];
            byte[] decoded = new byte[16];
            ident = '#';
            Complex cfac = new Complex(Math.Cos(phase0), Math.Sin(phase0));
            for (int i = 0; i < NSPM40; i++) c[i] = MulConj(c[i], cfac);
            softbits[0] = 0.0;
            softbits[1] = 0.0;
            for (int i = 0; i < 6; i++)
            {
                softbits[0] += c[i].Imaginary * pp_msk40[i + 6];
                softbits[0] += c[i + (NSPM40 - 5 - 1)].Imaginary * pp_msk40[i];
            }
            for (int i = 0; i < 12; i++) softbits[1] += c[i].Real * pp_msk40[i];
            for (int i = 1; i < 20; i++)
            {
                double sum01 = 0.0;
                for (int j = 0; j < 12; j++) sum01 += c[(i * 12 - 6) + j].Imaginary * pp_msk40[j];
                softbits[2 * i] = sum01;
                sum01 = 0.0;
                for (int j = 0; j < 12; j++) sum01 += c[(6 + i * 12 - 6) + j].Real * pp_msk40[j];
                softbits[2 * i + 1] = sum01;
                if (softbits[2 * i] >= 0.0) hardbits[2 * i] = 1;
                if (softbits[2 * i + 1] >= 0.0) hardbits[2 * i + 1] = 1;
            }
            if (softbits[0] >= 0.0) hardbits[0] = 1;
            if (softbits[1] >= 0.0) hardbits[1] = 1;
            int nbadsync1 = 0;
            for (int i = 0; i < 8; i++) nbadsync1 += (2 * hardbits[i] - 1) * s_msk40_2s8r[i];
            nbadsync1 = (8 - nbadsync1) / 2;
            if (nbadsync1 > 3) return 0;
            double sav = 0.0, s2av = 0.0;
            for (int i = 0; i < 40; i++) { sav += softbits[i]; s2av += softbits[i] * softbits[i]; }
            sav = sav / 40.0;
            s2av = s2av / 40.0;
            double ssig = Math.Sqrt(s2av - sav * sav);
            if (ssig == 0.0) ssig = 1.0;
            for (int i = 0; i < 40; i++) softbits[i] = softbits[i] / ssig;
            double sigma = 0.75;
            if (xsnr < 0.0) sigma = 0.75 - 0.11 * xsnr;
            for (int i = 0; i < 32; i++) llr[i] = 2.0 * softbits[i + 8] / (sigma * sigma);
            int niterations = MskLdpc.bpdecode40(llr, 5, decoded);
            if (niterations >= 0)
            {
                byte[] cw = new byte[32];
                MskLdpc.encode_msk40(decoded, cw);
                int nhammd = 0;
                double cord = 0.0;
                for (int i = 0; i < 32; i++)
                    if (cw[i] != hardbits[i + 8]) { nhammd++; cord += Math.Abs(softbits[i + 8]); }
                int imsg = 0;
                for (int i = 0; i < 16; i++) imsg = (imsg << 1) + (1 & decoded[15 - i]);
                int nrxrpt = imsg & 15;
                int nrxhash = (imsg - nrxrpt) / 16;
                if (nhammd <= 4 && cord < 0.65 && nrxrpt >= 7)
                {
                    if (check_hash_msk40(nrxhash, nrxrpt, ref msgreceived)) return 1;
                    else if (Swl)
                    {
                        if (check_hash_msk40_swl(nrxhash, nrxrpt, ref msgreceived)) return 2;
                        if (nsuccess == 0)
                        {
                            nsuccess = 3;
                            msgreceived = "<UNKNOWN CALLS " + nrxhash + "> " + MskTables.rpt_msk40[nrxrpt];
                        }
                    }
                }
            }
            return nsuccess;
        }
    }
}
