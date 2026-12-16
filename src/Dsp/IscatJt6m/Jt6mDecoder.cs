// YA-PING - porting in C# di decoder6m.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le modifiche
// IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Decoder JT6M (MSHV modo 6): wsjt1_jt6m, syncf0, synct, syncf1, decode6m, avemsg6m.
// Il livello del rumore (Jt6mLevel.Normalize, come NBMODES) va applicato dal chiamante prima di Decode.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace YAPING.Dsp.IscatJt6m
{
    public sealed class Jt6mDecoder : IMsDecoder
    {
        public MsMode Mode => MsMode.JT6M;
        public int SampleRate => 11025;

        const double DEC_SAMPLE_RATE = MsPom.DEC_SAMPLE_RATE;
        static readonly double twopi = MsPom.twopi;
        static readonly char[] pua_JT6M_RX = "0123456789., /#?$ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

        readonly MsInput inp = new MsInput();
        readonly double[] s2db_ = new double[646 * 44];   // s2db_[646][44]
        string s_time = "", s_MyCall = "NOT__EXIST";
        const double s_in_istart = 0.0;
        List<MsDecode> outl;

        public List<MsDecode> Decode(int[] samples, MsDecodeOptions o)
        {
            outl = new List<MsDecode>();
            s_time = o.Time ?? "";
            s_MyCall = string.IsNullOrEmpty(o.MyCall) ? "NOT__EXIST" : o.MyCall;
            if (!inp.Prepare(samples, samples.Length, o.Zap, o.DfTolerance)) return outl;
            wsjt1_jt6m(inp.static_dat0, inp.s_static_dat_count, o.DfTolerance, o.MinSigDb);
            return outl;
        }

        void Emit(params string[] cols) => outl.Add(new MsDecode { Columns = cols });

        void syncf0(double[] data, int jz, int NFreeze, int NTol, ref int jstart, ref double f0)
        {
            double smax;
            double[] s2_ = new double[6 * 128];
            double[] x = new double[512 + 10];
            Complex[] cx = new Complex[512 + 10];
            double df = DEC_SAMPLE_RATE / 512.0;
            int ia = (int)((f0 - 400) / df);
            int ib = (int)((f0 + 400) / df + 0.999);
            if (NFreeze == 1)
            {
                ia = (int)((f0 - NTol) / df);
                ib = (int)((f0 + NTol) / df + 0.999);
            }
            int nblk = jz / 256 - 6;
            for (int n = 0; n < nblk; n++)
            {
                int j = 256 * (n);
                Array.Copy(data, j, x, 0, 512);
                MsPom.four2a_r2c(cx, x, 512);
                for (int i = ia; i < ib; i++) x[i] = MsPom.ps_hv(cx[i]);
                int k = n % 6;
                // add(...,ib-ia+1): anche x[ib], che e' ancora un campione (come in MSHV)
                for (int i = 0; i < ib - ia + 1; i++) s2_[k * 128 + i + ia] = s2_[k * 128 + i + ia] + x[i + ia];
            }
            smax = 0.0;
            for (int i = ia; i < ib; i++)
            {
                for (int k = 0; k < 6; k++)
                {
                    int k1 = (k + 2) % 6;
                    int k2 = (k + 4) % 6;
                    double r = 0.5 * (s2_[k1 * 128 + i] + s2_[k2 * 128 + i]);
                    if (r == 0.0) r = 1.0;
                    double s = s2_[k * 128 + i] / r;
                    if (s > smax)
                    {
                        smax = s;
                        jstart = (k) * 256;
                        f0 = (double)i * df;
                    }
                }
            }
        }

        void synct(double[] data, int jz, ref int jstart, double f0)
        {
            const int NMAX = (1024 * 1024);
            int NB3 = 3 * 512;
            double smax;
            if (jz >= NMAX) return;
            Complex[] c = new Complex[jz + 2048];
            double dpha = twopi * f0 / DEC_SAMPLE_RATE;
            Complex dz = new Complex(Math.Cos(dpha), -Math.Sin(dpha));
            Complex z = MsPom.Inv(dz);
            for (int i = 0; i < jz; i++)
            {
                z = z * dz;
                c[i] = data[i] * z;
            }
            Complex zz = Complex.Zero, c1;
            for (int i = 0; i < 512; i++) zz = zz + c[i];
            c1 = c[0];
            c[0] = zz;
            for (int i = 1; i < jz - 512; i++)
            {
                zz = c[i - 1] + c[i + 510] - c1;   // (MSHV: i+510)
                c1 = c[i];
                c[i] = zz;
            }

            jstart = jstart + NB3;
            int nz = (jz - jstart) / NB3 - 0;
            smax = 0.0;
            int jstep = 256;
            int jbest = jstart;
            do
            {
                jstep = jstep / 2;
                jstart = jbest;
                for (int j = jstart - jstep; j < jstart + jstep; j += jstep)
                {
                    double s = 0.0, r = 0.0;
                    for (int n = 0; n < nz; n++)
                    {
                        int k = (n) * NB3 + j;
                        s = s + MsPom.ps_hv(c[k]);
                        r = r + MsPom.ps_hv(c[k + 512]) + MsPom.ps_hv(c[k + 1024]);
                    }
                    if (r == 0.0) r = 1.0;
                    s = 2.0 * s / r;
                    if (s > smax) { smax = s; jbest = j; }
                }
            } while (jstep > 0);
            jstart = jbest;
            if (jstart > NB3) jstart = jstart - NB3;
        }

        // syncf1: solo la stima fine di f0 (red[], lo spettro liscio e la rimozione della riga servono al display)
        void syncf1(double[] data, int jz, int jstart, ref double f0, int NFreeze, int DFTol)
        {
            const int NFFT = 16384, NQ = NFFT / 4;
            int NB3 = 3 * 512;
            double[] x = new double[NFFT + 10];
            Complex[] c = new Complex[NFFT / 2 + 10];
            double[] s = new double[NQ + 50];
            double df = (double)DEC_SAMPLE_RATE / (double)NFFT;
            int jstep = 10 * NB3;
            int nz = (jz - jstart) / jstep - 0;
            for (int n = 0; n < nz; n++)
            {
                Array.Clear(x, 0, NFFT);
                int k = (n) * jstep;
                for (int i = 0; i < 10; i++)
                {
                    int j = (i) * NB3;
                    Array.Copy(data, jstart + k + j, x, j, 512);
                }
                MsPom.four2a_r2c(c, x, NFFT);
                for (int i = 0; i < NQ; i++) x[i] = MsPom.ps_hv(c[i]);
                for (int i = 0; i < NQ; i++) s[i] = s[i] + x[i];
            }
            double fac = ((double)1.0 / NFFT) * ((double)1.0 / NFFT);
            for (int i = 0; i < NQ; i++) s[i] = fac * s[i];
            // smooth(s,NQ)
            double x0 = s[0];
            for (int i = 1; i < NQ - 1; i++)
            {
                double x1 = s[i];
                s[i] = 0.5 * s[i] + 0.25 * (x0 + s[i + 1]);
                x0 = x1;
            }

            double dftol = Math.Min(DFTol, 25.0);
            if (NFreeze == 1) dftol = DFTol;
            int ipk = 0;
            double smax = 0.0;
            int ia = (int)((double)(f0 - dftol) / df);
            int ib = (int)((double)(f0 + dftol) / df + 0.999);
            for (int i = ia; i < ib; i++)
                if (s[i] > smax) { smax = s[i]; ipk = i; }
            f0 = (double)ipk * df;
        }

        void decode6m(double[] data, int d_start, int jz, int minSigdb, int NFixLen, double f0)
        {
            double[] syncsig = new double[646];
            double[] @ref = new double[44];
            string msg_out = "", msg = "";
            Complex[] ct = new Complex[512];
            Complex[] c = new Complex[jz + 16];
            double offset = 20.6;
            double tping = 0.0, width;

            double dpha = twopi * f0 / DEC_SAMPLE_RATE;
            Complex dz = new Complex(Math.Cos(dpha), -Math.Sin(dpha));
            Complex z = MsPom.Inv(dz);
            for (int i = 0; i < jz; i++)
            {
                z = z * dz;
                c[i] = data[i + d_start] * z;
            }

            int nz = jz / (512 - 0);
            if (nz > 646) nz = 646;
            double fac = 1.0 / 512.0;
            for (int j = 0; j < nz; j++)
            {
                int i0 = 512 * (j);
                for (int i = 0; i < 512; i++) ct[i] = fac * c[i0 + i];
                MsPom.four2a_c2c(ct, 512, -1);
                for (int i = 0; i < 44; i++) s2db_[j * 44 + i] = MsPom.ps_hv(ct[i]);
                if (j % 3 == 0)
                    for (int i = 0; i < 44; i++) @ref[i] = @ref[i] + s2db_[j * 44 + i];
            }

            fac = (double)3.0 / (double)nz;
            for (int i = 0; i < 44; i++) @ref[i] = fac * @ref[i];
            @ref[0] = @ref[2];

            for (int j = 0; j < nz; j++)
            {
                double m = j % 3;
                int ja = (int)(j - m - 3);
                int jb = ja + 3;
                if (ja < 0) ja = ja + 3;
                if (jb > nz) jb = jb - 3;
                // ja e' gia' normalizzata, jb (=j) no: la dipendenza dal livello di MSHV/WSJT6
                syncsig[j] = 0.5 * (s2db_[ja * 44] + s2db_[jb * 44]) / @ref[0];
                syncsig[j] = MsPom.db(syncsig[j]) - offset;
                for (int i = 0; i < 44; i++)
                {
                    double div = @ref[i];
                    if (div == 0.0) div = 1.0;
                    s2db_[j * 44 + i] = s2db_[j * 44 + i] / div;
                }
            }

            int nslim = minSigdb;
            int ndf0 = MsPom.Ti(f0 - 1076.66);
            int n = 0, j0 = 0;
            double sbest = -1.0e9;
            int nsig = MsPom.Ti(sbest);
            double tping_best = 0.0, s_sbest = sbest;
            int max_count_msg = 46;
            int nsig_avg_c = 0, nsig_avg = 0;
            double width_all = 0.0;

            for (int j = 1; j < nz - 1; j += 3)
            {
                if (syncsig[j] >= (double)nslim)
                {
                    if ((n == 48) || (j != j0 + 3 && j0 != 0))
                    {
                        nsig = MsPom.Ti(sbest);
                        width = (512.0 / DEC_SAMPLE_RATE) * (1.5 * n + 1.0);
                        if (nsig >= nslim)
                        {
                            width_all += width;
                            nsig_avg += nsig;
                            nsig_avg_c++;
                            msg_out += msg;
                            msg = "";
                        }
                        n = 0;
                        sbest = -1.0e9;
                    }
                    j0 = j;
                    double smax1 = -1.0e9;
                    int ipk = 0;
                    for (int i = 1; i < 44; i++)
                        if (s2db_[j * 44 + i] > smax1) { smax1 = s2db_[j * 44 + i]; ipk = i; }
                    if (n == 0) tping = j * 512.0 / DEC_SAMPLE_RATE + (s_in_istart) / DEC_SAMPLE_RATE;
                    msg += pua_JT6M_RX[ipk - 1];
                    n++;

                    double smax2 = -1.0e9;
                    for (int i = 1; i < 44; i++)
                        if (s2db_[(j + 1) * 44 + i] > smax2) { smax2 = s2db_[(j + 1) * 44 + i]; ipk = i; }
                    msg += pua_JT6M_RX[ipk - 1];
                    n++;

                    double sig0 = Math.Pow(10.0, (0.1 * (syncsig[j] + offset)));
                    double sig = MsPom.db(0.5 * sig0 + 0.25 * (smax1 + smax2)) - offset;
                    sbest = sig > sbest ? sig : sbest;   // max_2double
                    if (sbest > s_sbest)
                    {
                        tping_best = tping;
                        s_sbest = sbest;
                    }
                }
            }

            nsig = MsPom.Ti(sbest);
            width = (512.0 / DEC_SAMPLE_RATE) * (1.5 * n + 1.0);
            if (n != 0 && nsig >= nslim)
            {
                if (nsig > 20) nsig = 20;
                width_all += width;
                nsig_avg += nsig;
                nsig_avg_c++;
                msg_out += msg;
            }
            if (msg_out.Length != 0)
            {
                msg_out = MsPom.FormatLongMsg(msg_out, max_count_msg);
                if (nsig_avg_c == 0) nsig_avg_c = 1;
                nsig_avg = nsig_avg / nsig_avg_c;
                Emit(s_time, MsPom.F(tping_best, 1), MsPom.F(width_all, 2), MsPom.I(nsig_avg), MsPom.I(ndf0),
                     msg_out, "All", MsPom.I(MsPom.Ti(f0)));
            }

            avemsg6m(nz, nslim, NFixLen, f0);
        }

        void avemsg6m(int nz, int nslim, int NFixLen, double f0)
        {
            double[] s2dc_ = new double[53 * 44];
            double[] wgt = new double[53];
            double[] acf = new double[430 + 646];
            string avemsg = "";
            double offset = 20.6;
            int msglen = 0;
            double nslim2 = (double)nslim - 9.0 + 4.0 * Math.Log10((double)624.0 / (double)nz);
            int k = 0;
            double sum = 0.0;
            int nsum = 0;
            int max_count_msg = 46;

            for (int j = 0; j < nz; j++)
            {
                if (j % 3 == 0)
                {
                    sum = sum + s2db_[j * 44];
                    nsum = nsum + 1;
                }
                else
                {
                    Array.Copy(s2db_, j * 44, s2db_, k * 44, 44);
                    k++;
                }
            }
            if (nsum == 0) nsum = 1;
            double sig = (double)sum / (double)nsum;
            int nsig = MsPom.Ti(MsPom.db(sig) - offset);

            int kz = k;
            for (int lag = 0; lag < kz - 0; lag++)
            {
                sum = 0.0;
                for (int j = 0; j < kz - lag; j++)
                {
                    int a = j * 44, b = (j + lag) * 44;
                    for (int i = 0; i < 44; i++) sum = sum + s2db_[a + i] * s2db_[b + i];
                }
                acf[lag] = sum;
            }
            double acf0 = acf[0];
            if (acf0 == 0.0) acf0 = 1.0;
            for (int lag = 0; lag < kz - 0; lag++) acf[lag] = acf[lag] / acf0;

            int lmsg1 = NFixLen / 256;
            int lmsg2 = NFixLen - (256 * lmsg1);
            if (lmsg1 % 2 == 1) lmsg1 = lmsg1 + 1;
            if (lmsg2 % 2 == 1) lmsg2 = lmsg2 + 1;
            double smax = -1.0e9;
            for (int ip = 4; ip <= 52; ip += 2)
            {
                double f = 1.0 / (double)(ip);
                double s = 0.0;
                if (NFixLen != 0 && ip != 4 && ip != lmsg1 && ip != lmsg2) continue;
                for (int lag = 0; lag < kz - 0; lag++) s = s + acf[lag] * Math.Cos(twopi * f * lag);
                if (s > smax) { smax = s; msglen = ip; }
            }

            if (msglen == 0) return;   // (MSHV: fmod per zero, solo con spettri NaN)
            for (int j = 0; j < kz; j++)
            {
                k = j % msglen;
                for (int i = 0; i < 44; i++) s2dc_[k * 44 + i] = s2db_[j * 44 + i] + s2dc_[k * 44 + i];
                wgt[k] = wgt[k] + 1.0;
            }

            int ipk = 0;
            for (int j = 0; j < msglen; j++)
            {
                smax = -1.0e9;
                for (int i = 1; i < 44; i++)
                {
                    double div = wgt[j];
                    if (div == 0.0) div = 1.0;
                    s2dc_[j * 44 + i] = s2dc_[j * 44 + i] / div;
                    if (s2dc_[j * 44 + i] > smax) { smax = s2dc_[j * 44 + i]; ipk = i; }
                }
                avemsg += pua_JT6M_RX[ipk - 1];
            }
            int ndf0 = MsPom.Ti(f0 - 1076.66);
            if (nsig > nslim2)
            {
                avemsg = MsPom.FormatFoldMsg(avemsg);
                bool f_align = false;
                avemsg = MsPom.AlignMsgSpecWord(avemsg, "CQ", ref f_align);
                if (!f_align) avemsg = MsPom.AlignMsgSpecWord(avemsg, "QRZ", ref f_align);
                if (!f_align) avemsg = MsPom.AlignMsgSpecWord(avemsg, s_MyCall, ref f_align);
                avemsg = MsPom.RemWSpacesInside(avemsg);
                avemsg = MsPom.RemBegEndWSpaces(avemsg);
                double width = 0.0;
                double time_sec = 1.0 / DEC_SAMPLE_RATE * (s_in_istart);
                avemsg = MsPom.FormatLongMsg(avemsg, max_count_msg);
                Emit(s_time, MsPom.F(time_sec, 1), MsPom.F(width, 2), MsPom.I(nsig), MsPom.I(ndf0),
                     avemsg, "* " + MsPom.I(msglen), MsPom.I(MsPom.Ti(f0)));
            }
        }

        // spec2d di MSHV ridotto a cio' che serve a JT6M: sigma<0 solo se le fette piu' deboli (25%) sono mute
        static double spec2dSigma(double[] data, int jz)
        {
            const int NFFT = 256, NQ = NFFT / 4, bins = 5;
            int nstep = 221;
            int nz = jz / nstep - 0;
            if (nz <= 0) return -999.0;
            double[] x = new double[NFFT];
            Complex[] c = new Complex[NFFT];
            double[] s = new double[nz];
            double[] s2_ = new double[nz * NQ];
            for (int n = 0; n < nz; n++)
            {
                int j = (n) * nstep;
                Array.Copy(data, j, x, 0, NFFT);
                MsPom.four2a_r2c(c, x, NFFT);
                double sum1 = 0.0;
                for (int i = 0; i < NQ; i++)
                {
                    s2_[n * NQ + i] = MsPom.ps_hv(c[bins + i]);
                    sum1 = sum1 + s2_[n * NQ + i];
                }
                s[n] = sum1 / (double)NQ;
            }
            int[] indx = new int[nz];
            for (int i = 0; i < nz; i++) indx[i] = i;
            double[] key = (double[])s.Clone();
            Array.Sort(key, indx);
            double[] ps2 = new double[128];
            for (int j = 0; j < nz / 4; j++)
            {
                int k = indx[j];
                for (int i = 0; i < NQ; i++) ps2[i + bins] = ps2[i + bins] + s2_[k * NQ + i];
            }
            double sum = 0.0;
            for (int i = bins; i < 59; i++) sum = sum + ps2[i];
            return sum == 0.0 ? -999.0 : 1.0;
        }

        void wsjt1_jt6m(double[] static_dat, int s_static_dat_count, int DFTol, int nslim)
        {
            int jz = s_static_dat_count;
            int jstart = 0;
            int MouseDF = 0;
            int NFreeze = 0;
            for (int i = 0; i < jz; i++) static_dat[i] = static_dat[i] / 25.0;   // «Why is it level-sensitive?»
            double sigma = spec2dSigma(static_dat, jz);
            if ((double)jz / DEC_SAMPLE_RATE < 3.9 || sigma < 0.0) return;

            double f0 = 1076.66;
            if (NFreeze >= 1) f0 = 1076.66 + MouseDF;
            double f00 = f0;
            syncf0(static_dat, jz, NFreeze, DFTol, ref jstart, ref f0);
            synct(static_dat, jz, ref jstart, f0);
            syncf1(static_dat, jz, jstart, ref f0, NFreeze, DFTol);
            jz -= jstart;
            int NFixLen = 0;
            if (NFreeze == 0 || Math.Abs(f0 - f00) < (double)DFTol)
                decode6m(static_dat, jstart, jz, nslim, NFixLen, f0);
        }
    }
}
