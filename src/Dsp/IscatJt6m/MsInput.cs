// YA-PING - porting in C# di decoderms.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le modifiche
// IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Preparazione del periodo come DecoderMs::SetDecode (media, dtrim, scala 24 bit) e inizio di StrtDecode
// (ZAP: avesp2 + bzap, potenza media). Copie private per ISCAT e JT6M.
using System;
using System.Numerics;

namespace YAPING.Dsp.IscatJt6m
{
    internal sealed class MsInput
    {
        const double DEC_SAMPLE_RATE = MsPom.DEC_SAMPLE_RATE;
        const int MAXCOUNT = 30 * 11025;
        // static_dat0 resta fra un periodo e l'altro come in MSHV: ana932 e spec2d leggono oltre s_static_dat_count
        public readonly double[] static_dat0 = new double[524288 + 4096];
        readonly int[] raw_in_s = new int[MAXCOUNT];
        public int s_static_dat_count;
        public double s_basevb;

        // valore che ssort trova oltre la fine di power[] nella prima pctile di flatten: in MSHV e' ref2[jz] non
        // inizializzato, nello stack del thread di decodifica (0 nel thread nuovo, cioe' alla prima decodifica)
        const double FLATTEN_REF2_GUARD = 0.0;

        /// <summary>SetDecode + parte comune di StrtDecode. false: niente da decodificare (come i return/goto c900 di MSHV).</summary>
        public bool Prepare(int[] raw, int count_q, bool s_nzap, int dfTolerance)
        {
            if (count_q < 1024) return false;
            s_static_dat_count = (int)Math.Min(30 * DEC_SAMPLE_RATE, count_q);
            int cnt = s_static_dat_count;

            double sum = 0.0;
            for (int i = 0; i < cnt; ++i) sum = sum + raw[i];
            int nave = (int)((double)sum / (double)cnt);
            for (int i = 0; i < cnt; ++i) raw_in_s[i] = unchecked(raw[i] - nave);

            // modi vecchi: dtrim solo se piu' di 14 s
            if (cnt > 14 * DEC_SAMPLE_RATE) dtrim(raw_in_s, cnt);

            sum = 0.0;
            for (int i = 0; i < cnt; ++i)
            {
                static_dat0[i] = (double)raw_in_s[i] * 0.000390625;   // 2.70: scala da 24 bit
                sum = sum + static_dat0[i];
            }
            double ave = (double)sum / (double)cnt;
            for (int j = 0; j < cnt; ++j) static_dat0[j] = (static_dat0[j] - ave);

            // StrtDecode: ZAP (MSHV SetZap), solo decodifica del periodo intero (mousebutton 0)
            if (s_nzap)
            {
                double[] fzap = new double[200];
                if (cnt > 100000) avesp2(static_dat0, cnt, 2, dfTolerance, fzap);
                // altrimenti s_zap_count: SetZapData non si usa, fzap resta vuoto
                bzap(static_dat0, cnt, 1, fzap);
            }

            double sq = 0.0;
            for (int j = 0; j < cnt; j++) sq = sq + static_dat0[j] * static_dat0[j];
            double avesq = (double)sq / cnt;
            s_basevb = MsPom.db(avesq) - 44.0;
            if (avesq == 0.0) return false;
            return true;   // nforce=1: nessun controllo su basevb
        }

        // DecoderMs::dtrim (IC8TEM: quadrati in double)
        static void dtrim(int[] dat, int count)
        {
            double[] ssq = new double[1000];
            double sumsq = 0.0;
            int nz = (int)(count / 1000.0);
            int k = 0, ix;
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
                if (ssq[ix] < (avesq / 3.0) || ssq[ix] > (3.0 * avesq)) goto c10;
            ix = 0;
        c10:
            int ia = (ix + 1) * nz;
            if (ix == 0) ia = 0;
            if (ia > 0) for (int j = 0; j < ia; j++) dat[j] = 0;
        }

        // DecoderMs::ps
        static void ps(double[] dat, int dat_begin, int nfft, double[] s, double[] x, Complex[] c)
        {
            int nh = nfft / 2;
            for (int i = 0; i < nfft; i++) x[i] = dat[i + dat_begin] / 128.0;
            MsPom.four2a_r2c(c, x, nfft);
            double fac = (double)1.0 / nfft;
            for (int i = 0; i < nh; i++) s[i] = fac * MsPom.ps_hv(c[i]);
        }

        const int S2W = 558;   // s2_[324][558]

        static void flatten(double[] s2_, int nbins, int jz, double[] psa, double[] @ref, double[] birdie, double[] variance)
        {
            double[] ref2 = new double[750];
            double[] power = new double[750];
            double facmax;
            int kpk, nsum;
            for (int j = 0; j < jz; j++)
            {
                double s = 0.0;
                for (int i = 0; i < nbins; i++) s = s + s2_[j * S2W + i];
                power[j] = s;
            }
            ref2[jz] = FLATTEN_REF2_GUARD;
            double xmedian = MsPom.pctile(power, 0, ref2, jz, 50);
            if (jz < 5) return;

            for (int i = 0; i < nbins; i++)
            {
                double s = 0.0;
                nsum = 0;
                for (int j = 0; j < jz; j++)
                    if (power[j] <= xmedian) { s = s + s2_[j * S2W + i]; nsum++; }
                if (nsum == 0) nsum = 1;
                s = (double)s / nsum;
                if (s == 0.0) s = 1.0;
                double sq = 0.0;
                for (int j = 0; j < jz; j++)
                    if (power[j] <= xmedian)
                        sq = sq + (((s2_[j * S2W + i] / s) - 1.0) * ((s2_[j * S2W + i] / s) - 1.0));
                variance[i] = (double)sq / nsum;
            }

            for (int i = 0; i < nbins; i++) { psa[i] = 0.0; @ref[i] = 0.0; }
            nsum = 0;
            for (int j = 0; j < jz; j++)
            {
                for (int i = 0; i < nbins; i++) psa[i] = psa[i] + s2_[j * S2W + i];
                if (power[j] <= xmedian)
                {
                    for (int i = 0; i < nbins; i++) @ref[i] = @ref[i] + s2_[j * S2W + i];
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
            for (int i = 0; i < nbins - 6; i++) @ref[i + 3] = ref2[i + 3];

            // in MSHV ssort legge anche ref2[nbins-6], rimasto dal ciclo qui sopra
            xmedian = MsPom.pctile(@ref, 3, ref2, nbins - 6, 50);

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
                for (int j = 0; j < jz; j++) s2_[j * S2W + i] = fac * s2_[j * S2W + i];
                psa[i] = MsPom.db(psa[i]) + 25.0;
                @ref[i] = MsPom.db(@ref[i]) + 25.0;
                birdie[i] = MsPom.db(birdie[i]) + 25.0;
            }
        }

        // DecoderMs::avesp2 (NFreeze=0, MouseDF=0: la tolleranza non conta)
        static void avesp2(double[] dat, int jza, int nadd, int DFTolerance, double[] fzap)
        {
            double[] psa = new double[2048];
            double[] @ref = new double[558];
            double[] birdie = new double[558];
            double[] variance = new double[558];
            double[] s2_ = new double[324 * S2W];
            double[] x = new double[16386];
            Complex[] c = new Complex[8192];
            int iz = 557;
            double df = DEC_SAMPLE_RATE / 2048.0;
            int nfft = nadd * 1024;
            int jz = jza / nfft;
            if (jz > 324) jz = 324;
            for (int j = 0; j < jz; j++)
            {
                int k = (j - 0) * nfft + 1;
                ps(dat, k, nfft, psa, x, c);
                Array.Copy(psa, 0, s2_, j * S2W, iz);
            }
            flatten(s2_, 557, jz, psa, @ref, birdie, variance);

            Array.Clear(fzap, 0, 200);
            int ia = (int)(300 / df);
            int ib = (int)(2700 / df);
            int n = 0;
            for (int i = ia; i <= ib; i++)
            {
                if (birdie[i] - @ref[i] > 3.0)
                {
                    double f = i * df;
                    // NFreeze==0
                    if (n < 200 && variance[i - 1] < 2.5 && variance[i] < 2.5 && variance[i + 1] < 2.5)
                    {
                        fzap[n] = f;
                        n++;
                    }
                }
            }
        }

        // DecoderMs::bzap: toglie le portanti trovate da avesp2 e l'audio sotto 70 Hz e sopra 2700 Hz
        static void bzap(double[] dat, int jz, int nadd, double[] fzap)
        {
            double xn = Math.Log((double)jz) / Math.Log(2.0);
            int n = (int)xn;
            if ((xn - n) > 0.0) n++;
            int nfft = (int)Math.Pow(2, n);
            if (nadd == 0) nadd = 1;
            int nh = nfft / nadd;
            int nq = nh / 2;
            double[] x = new double[nfft + 10];
            Complex[] c = new Complex[nfft + 10];   // c[nq] (Nyquist) non si scrive mai: qui resta 0
            for (int i = 0; i < jz; i++) x[i] = dat[i];
            MsPom.four2a_r2c(c, x, nfft);

            double df = DEC_SAMPLE_RATE / (double)(nadd * nfft);
            double tol = 10.0;
            int itol = (int)(2.0 / df);
            for (int izap = 0; izap < 200; izap++)
            {
                if (fzap[izap] == 0.0) break;
                int ia1 = (int)((fzap[izap] - tol) / df);
                int ib1 = (int)((fzap[izap] + tol) / df);
                double smax = 0.0;
                int ipk = 0;
                for (int i = ia1; i <= ib1; i++)
                {
                    double s = MsPom.ps_hv(c[i]);
                    if (s > smax) { smax = s; ipk = i; }
                }
                fzap[izap] = df * (ipk - 0);
                for (int i = ipk - itol; i <= ipk + itol; i++)
                    if (i >= 0) c[i] = Complex.Zero;   // (MSHV scriverebbe fuori dall'array con ipk=0)
            }

            int ia = (int)(70.0 / df);
            for (int i = 0; i < ia; i++) c[i] = Complex.Zero;
            ia = (int)(2700.0 / df);
            for (int i = ia; i < nq + 0; i++) c[i] = Complex.Zero;
            for (int i = 1; i < nq; i++) c[nh + 1 - i] = Complex.Conjugate(c[i]);

            MsPom.four2a_c2r(c, x, nh);
            double fac = (double)1.0 / nfft;
            for (int i = 0; i < jz / nadd; i++) dat[i] = fac * x[i];
        }
    }
}
