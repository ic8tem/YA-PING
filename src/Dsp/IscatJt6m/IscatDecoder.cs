// YA-PING - porting in C# di decoderiscat.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le modifiche
// IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Decoder ISCAT-A (MSHV modo 4) e ISCAT-B (modo 5): wsjt1_iscat, ana932, synciscat, iscat.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace YAPING.Dsp.IscatJt6m
{
    public sealed class IscatDecoder : IMsDecoder
    {
        public MsMode Mode => MsMode.ISCAT;
        public int SampleRate => 11025;

        const double DEC_SAMPLE_RATE = MsPom.DEC_SAMPLE_RATE;
        const int nsync_rx = 4, nlen_rx = 2, ndat_rx = 18;
        static readonly char[] c_ISCAT_RX = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ /.?@-".ToCharArray();

        readonly MsInput inp = new MsInput();
        // spazi di lavoro per istanza (in MSHV allocati a ogni periodo)
        readonly Complex[] cdat_w = new Complex[262145 * 2 + 10];
        readonly Complex[] cdat_seg = new Complex[30 * 3101];
        readonly double[] s0_ = new double[5601 * 289];
        // fs0_[96][289] e un margine: MSHV legge fs0_[96][..] (fuori dall'array, nello stack) quando ja o jj valgono 96
        readonly double[] fs0_ = new double[98 * 289];

        string s_time = "";
        List<MsDecode> outl;

        public List<MsDecode> Decode(int[] samples, MsDecodeOptions o)
        {
            outl = new List<MsDecode>();
            s_time = o.Time ?? "";
            int mode4 = (o.IscatSubmode == 'B' || o.IscatSubmode == 'b') ? 2 : 1;
            if (!inp.Prepare(samples, samples.Length, o.Zap, o.DfTolerance)) return outl;
            wsjt1_iscat(inp.static_dat0, inp.s_static_dat_count, mode4, false, o.DfTolerance, o.MinSigDb);
            return outl;
        }

        void Emit(params string[] cols) => outl.Add(new MsDecode { Columns = cols });

        int ana932(double[] dat, int npts0, Complex[] cdat)
        {
            if (npts0 == 0) npts0 = 1;
            int n = (int)(Math.Log((double)npts0) / Math.Log(2.0));
            int nfft1 = (int)Math.Pow(2, (n + 1));
            int nfft2 = (int)((double)9.0 * nfft1 / 32.0);
            // in MSHV cdat si riempie con fac*cmplx(dat(2i-1),dat(2i)), ma four2a_d2c lo sovrascrive con l'r2c di dat
            MsPom.four2a_r2c(cdat, dat, nfft1);          // r2c avanti (senza fac)
            MsPom.four2a_c2c(cdat, nfft2, 1);             // c2c indietro
            return (int)((double)npts0 * 9.0 / 32.0);
        }

        static readonly int[] icos = { 0, 1, 3, 2 };

        void synciscat(Complex[] cdat, int npts, ref int jsym, int DFTolerance, int mode4,
                       ref double xsync, ref double sig, ref int ndf0, ref int msglen, ref int ipk, ref int jpk, ref int idf)
        {
            double sigbest = -20.0;
            int ndf0best = 0, msglenbest = 0, ipkbest = 0, jpkbest = 0, ipk2 = 0;
            double fsample = 3100.78125;
            int nsps = 144 / mode4;
            int nsym = npts / nsps - 0;
            int nblk = nsync_rx + nlen_rx + ndat_rx;
            int nfft = 2 * nsps;
            int kstep = nsps / 4;
            double df = fsample / nfft;
            double fac = 1.0 / 1000.0;
            Complex[] c = new Complex[nfft];
            double[] sref = new double[289];
            double[] tmp = new double[289];   // in MSHV non inizializzato: il primo pctile (sref[3]) non si usa
            int nh = 3, npct = 40;
            double[] savg = new double[289];

            int ia = 0 - kstep;
            for (int j = 0; j < 4 * nsym; j++)
            {
                ia += kstep;
                int ib0 = ia + nsps;
                if (ib0 > npts) break;
                for (int x = 0; x < nsps; x++) c[x] = fac * cdat[x + ia];
                for (int h = nsps; h < nfft; h++) c[h] = Complex.Zero;
                MsPom.four2a_c2c(c, nfft, -1);
                int row = j * 289;
                for (int i = 0; i < nfft; i++)
                {
                    s0_[row + i] = MsPom.ps_hv(c[i]);
                    savg[i] += s0_[row + i];
                }
            }

            jsym = 4 * nsym;
            for (int i = 0; i < 289; i++) savg[i] = (double)savg[i] / jsym;

            for (int i = nh; i < nfft - nh; i++) sref[i] = MsPom.pctile(savg, i - nh, tmp, 2 * nh + 1, npct);
            for (int i = 0; i < nh; i++)
            {
                sref[i] = sref[nh + 10];
                sref[(nfft - nh + 0) + i] = sref[(nfft - nh - 1)];
            }

            // normalizza gli spettri (anche le righe non riscritte in questo segmento, come in MSHV)
            for (int i = 0; i < nfft; i++)
            {
                fac = (1.0 / sref[i]);
                if (i < 10) fac = 1.0 / savg[10];
                for (int j = 0; j < jsym; j++) s0_[j * 289 + i] = fac * s0_[j * 289 + i];
            }

            double nfold = (double)jsym / 96.0;
            int jb = (int)(96.0 * nfold);
            double xsyncbest = 0.0;
            Array.Clear(fs0_, 0, 96 * 289);
            for (int j = 0; j < jb; j++)
            {
                int k = j % (4 * nblk);
                int ii = (int)(idf * (double)(j - jb / 2.0) / (double)jb);
                ia = (int)Math.Max(0 - ii, 0);
                int ib1 = (int)Math.Min(nfft - ii, nfft);
                for (int i = ia; i <= ib1; i++) fs0_[k * 289 + i] += s0_[j * 289 + i + ii];
            }
            double @ref = nfold * 4.0;

            int i0 = 26;
            if (mode4 == 1) i0 = 94;
            ia = i0 - (int)((double)DFTolerance / df);
            int ib = i0 + (int)((double)DFTolerance / df);
            if (ia < 0) ia = 0;
            if (ib > nfft - 3) ib = nfft - 3;

            double smax = 0.0;
            ipk = 0;
            jpk = 0;
            for (int j = 0; j < 4 * nblk; j++)
            {
                for (int i = ia; i <= ib; i++)
                {
                    double ss = 0.0;
                    for (int n = 0; n < 4; n++)
                    {
                        int k = j + 4 * n;
                        if (k > 95) k = k - 96;
                        ss = ss + fs0_[k * 289 + i + 2 * icos[n]];
                    }
                    if (ss > smax) { smax = ss; ipk = i; jpk = j; }
                }
            }

            xsync = smax / @ref - 1.0;
            if (nfold < 26) xsync = xsync * Math.Sqrt(nfold / 26.0);
            xsync = xsync - 0.5;

            sig = (MsPom.db(smax / @ref - 1.0) - 15.0);
            if (mode4 == 1) sig = sig - 5.0;
            ndf0 = (int)(df * (ipk - i0));

            smax = 0.0;
            // con jpk=77 o 81 ja/jj valgono 96: MSHV legge oltre fs0_ (stack di iscat, comportamento indefinito); qui righe a zero
            int ja = jpk + 16 - 1;
            if (ja > 4 * nblk) ja = ja - 4 * nblk;
            int jj = jpk + 20 - 1;
            if (jj > 4 * nblk) jj = jj - 4 * nblk;
            for (int i = ipk; i <= ipk + 80; i += 2)
            {
                double ss = fs0_[ja * 289 + i] + fs0_[jj * 289 + i + 10];
                if (ss > smax) { smax = ss; ipk2 = i; }
            }

            msglen = (ipk2 - ipk) / 2;
            if (msglen < 2 || msglen > 39) goto c22;
            if (xsync >= xsyncbest)
            {
                xsyncbest = xsync;
                sigbest = sig;
                ndf0best = ndf0;
                msglenbest = msglen;
                ipkbest = ipk;
                jpkbest = jpk;
            }
        c22:
            xsync = xsyncbest;
            sig = sigbest;
            ndf0 = ndf0best;
            msglen = msglenbest;
            ipk = ipkbest;
            jpk = jpkbest;
        }

        void iscat(Complex[] cdat0, int npts0, double t2, bool pick, int MinSigdB, int DFTolerance, int mode4)
        {
            string msg = "", msg1 = "", msgbig = "";
            Complex[] cdat = cdat_seg;
            Array.Clear(s0_, 0, s0_.Length);
            double[] fs1_ = new double[60 * 42];
            bool last = false;

            double fsample = 3100.78125;
            int nsps = 144 / mode4;
            double bigworst = -1.0e30, bigxsync = 0.0, bsigbig = -1.0e30;
            int msglenbig = 0, ndf0big = 0, nfdotbig = 0;
            double bigt2 = 0.0, bigavg = 0.0, bigtana = 0.0;
            double worst = 0.0, avg = 1.0;
            int ndf0 = 0, ipk3 = 0;
            double tana = 0.0, isync;
            int nfdot = 0;
            double xsync = 0.0;
            int msglen = 0, idf = 0, jsym = 0, jpk = 0, ipk = 0, nsig = 0, nworst = 0;
            double sig = 0.0;
            int navg = 0;
            string csync = "";
            string[] list_1 = null, list_2 = null;
            bool f_msg_1 = false;
            int[] nsum = new int[60];

            for (int inf = 1; inf <= 6; inf++)
            {
                int nframes = (int)Math.Pow(2, inf);
                if (nframes * 24 * nsps > npts0)
                {
                    nframes = npts0 / (24 * nsps);
                    last = true;
                }
                int npts = nframes * 24 * nsps;
                for (int ia = 0; ia < (npts0 - npts); ia += npts)
                {
                    double sum;
                    int mpk = -1, k, n, nblk;
                    double nfold, jb;
                    for (int i = 0; i < npts; i++) cdat[i] = cdat0[i + ia];

                    double t3 = ((double)ia + (double)0.5 * npts) / fsample + 0.9;
                    if (pick) t3 = t2 + t3;

                    synciscat(cdat, npts, ref jsym, DFTolerance, mode4, ref xsync, ref sig, ref ndf0, ref msglen, ref ipk, ref jpk, ref idf);
                    nfdot = (int)(idf * 0.0);

                    isync = xsync;
                    if (msglen == 0 || isync < Math.Max((double)MinSigdB, 0))
                    {
                        msglen = 0;
                        worst = 1.0;
                        avg = 1.0;
                        ndf0 = 0;
                        continue;
                    }

                    ipk3 = 0;
                    nblk = nsync_rx + nlen_rx + ndat_rx;
                    Array.Clear(fs1_, 0, fs1_.Length);
                    Array.Clear(nsum, 0, 60);
                    nfold = jsym / 96.0;
                    jb = 96.0 * nfold;
                    k = 0;
                    n = 0;
                    for (int j = jpk; j <= jsym; j += 4)
                    {
                        double km = k % nblk;
                        if (km > 5)
                        {
                            int m = n % msglen;
                            int ii = (int)(idf * (double)(j - jb / 2.0) / (double)jb);
                            for (int i = 0; i < 42; i++)
                            {
                                int iii = ii + ipk + 2 * i;
                                if (iii >= 0 && iii <= 288) fs1_[m * 42 + i] += s0_[j * 289 + iii];
                            }
                            n++;
                            nsum[m] = nsum[m] + 1;
                        }
                        k++;
                    }

                    for (int m = 0; m < msglen; m++)
                        for (int x = 0; x < 42; x++)
                        {
                            double div = (double)nsum[m];
                            if (div == 0.0) div = 1.0;
                            fs1_[m * 42 + x] = fs1_[m * 42 + x] / div;
                        }

                    msg = "";
                    msg1 = "";
                    worst = 9999.0;
                    sum = 0.0;
                    for (int m = 0; m < msglen; m++)
                    {
                        double smax = 0.0, smax2 = 0.0;
                        for (int i = 0; i < 42; i++)
                            if (fs1_[m * 42 + i] > smax) { smax = fs1_[m * 42 + i]; ipk3 = i; }
                        for (int i = 0; i < 42; i++)
                            if (fs1_[m * 42 + i] > smax2 && i != ipk3) smax2 = fs1_[m * 42 + i];
                        double rr = 0.0;
                        if (smax2 > 0.0) rr = smax / smax2;
                        sum += rr;
                        if (rr < worst) worst = rr;
                        if (ipk3 == 40) mpk = m;
                        msg1 += c_ISCAT_RX[ipk3];
                    }
                    avg = sum / msglen;
                    if (mpk != -1 && mpk < msglen)
                    {
                        msg += MsPom.Mid(msg1, mpk + 1, (msg1.Length - (mpk + 1)));
                        msg += MsPom.Mid(msg1, 0, mpk - 0);
                    }
                    else msg += msg1;

                    if (worst > bigworst)
                    {
                        bigworst = worst;
                        bigavg = avg;
                        bigxsync = xsync;
                        bsigbig = sig;
                        ndf0big = ndf0;
                        nfdotbig = nfdot;
                        msgbig = msg;
                        msglenbig = msglen;
                        bigt2 = t3;
                        bigtana = nframes * 24.0 * nsps / fsample;
                    }

                    isync = xsync;
                    if (avg > 2.5 && xsync >= Math.Max((double)MinSigdB, 1.5) && bigworst > 2.0)
                    {
                        nsig = MsPom.Ti(sig);
                        nworst = MsPom.Ti(10.0 * (worst - 1.0));
                        navg = MsPom.Ti(10.0 * (avg - 1.0));
                        if (nworst > 10) nworst = 10;
                        if (navg > 10) navg = 10;
                        tana = nframes * 24.0 * nsps / fsample;
                        csync = " ";
                        if (isync >= 1) csync = "* ";
                        if (msg.Length != 0 && !f_msg_1)
                        {
                            list_1 = new[] { s_time, MsPom.I(MsPom.Ti(isync)), MsPom.I(nsig), MsPom.F(t2, 1), MsPom.I(ndf0), MsPom.I(nfdot),
                                             msg, csync + MsPom.I(msglen), MsPom.I(nworst), MsPom.I(navg), MsPom.F(tana, 1) };
                            f_msg_1 = true;
                        }
                    }
                }
                if (last) break;
            }

            worst = bigworst;
            avg = bigavg;
            xsync = bigxsync;
            sig = bsigbig;
            ndf0 = ndf0big;
            nfdot = nfdotbig;
            msg = msgbig;
            msglen = msglenbig;
            t2 = bigt2;
            tana = bigtana;

            isync = xsync;
            nworst = MsPom.Ti(10.0 * (worst - 1.0));
            navg = MsPom.Ti(10.0 * (avg - 1.0));
            if (nworst > 10) nworst = 10;
            if (navg > 10) navg = 10;

            if (navg <= 0 || isync < Math.Max(MinSigdB, 0))
            {
                msg = "";
                nworst = 0; navg = 0; ndf0 = 0; nfdot = 0;
                sig = -20.0;
                msglen = 0;
                tana = 0.0;
                t2 = 0.0;
            }
            if (isync >= 1) csync = "* ";
            nsig = MsPom.Ti(sig);

            bool f_msg_2 = true;
            int nf1 = -DFTolerance, nf2 = DFTolerance;
            if (ndf0 < nf1 || ndf0 > nf2 || msg.Length == 0) f_msg_2 = false;
            else
                list_2 = new[] { s_time, MsPom.I(MsPom.Ti(isync)), MsPom.I(nsig), MsPom.F(t2, 1), MsPom.I(ndf0), MsPom.I(nfdot),
                                 msg, csync + MsPom.I(msglen), MsPom.I(nworst), MsPom.I(navg), MsPom.F(tana, 1) };

            if (f_msg_1) Emit(list_1);
            if (f_msg_2) Emit(list_2);
        }

        void wsjt1_iscat(double[] dat, int dat_count, int mode4, bool pick, int DFTolerance, int MinSigdB)
        {
            int jz = dat_count;
            double t2 = 0.0;
            jz = (int)Math.Min(jz, 30.0 * DEC_SAMPLE_RATE);
            int npts = ana932(dat, jz, cdat_w);
            iscat(cdat_w, npts, t2, pick, MinSigdB, DFTolerance, mode4);
        }
    }
}
