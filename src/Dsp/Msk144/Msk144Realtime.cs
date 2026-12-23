// YA-PING - MSK144 in tempo reale: porting in C# di msk_144_40_rtd, msk144spd, msk144sync, msk144_freq_search (decodermsk144.cpp)
// e di msk40spd, msk40sync, msk40_freq_search (decodermsk40.cpp) di MSHV (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le
// modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Blocchi di 7168 campioni a 12000 Hz (0,6 s), uno ogni 3584 (0,3 s), come WSJT-X e MSHV.
// Omessi: MSKMS (rapporto dalla durata del ping), equalizzazione Rx, colori e segnali Qt.
using System;
using System.Collections.Generic;
using System.Numerics;
using static YAPING.Dsp.Msk144.MskMath;

namespace YAPING.Dsp.Msk144
{
    public sealed partial class Msk144Decoder
    {
        public const int RtBlock = 7168, RtStep = 3584;
        const int RtFft = 8192;
        const int RtMaxCand = 7;

        // stato fra un blocco e l'altro
        bool rtFirst = true;
        double rtSec0, rtNoise = -1.0;
        string rtTimeLast = "", rtMsgLast = "", rtMsgLastSwl = "";
        int rtSnrLast = -99, rtSnrLastSwl = -99;
        readonly string[] recent_shmsgs = new string[50];
        readonly MskNoise.ZapState rtZap = new MskNoise.ZapState();

        // vettori di lavoro (nessuna allocazione grande a ogni blocco)
        readonly double[] rtDat = new double[RtFft];
        readonly Complex[] rtCdat = new Complex[RtFft];
        readonly Complex[] rtShift = new Complex[8 * NSPM];                  // cdat2 della ricerca di frequenza
        readonly Complex[] rtSum = new Complex[NSPM], rtSum2 = new Complex[2 * NSPM];
        readonly double[] rtXcc = new double[NSPM], rtXccs = new double[NSPM];
        readonly Complex[] rtC = new Complex[NSPM + 10], rtCt = new Complex[NSPM + 10];
        readonly Complex[] rtTmp = new Complex[NSPM], rtTmp40 = new Complex[240], rtFrames = new Complex[3 * NSPM];
        readonly double[] rtTone = new double[NSPM], rtSoft = new double[144];
        readonly double[] rtDet = new double[150], rtDet2 = new double[150], rtFer = new double[150];
        readonly int[] rtIdx = new int[158];

        static readonly int[][] rtPatShort =
        {
            new[] { 0, 1, 0 }, new[] { 1, 0, 0 }, new[] { 0, 0, 1 }, new[] { 1, 1, 0 }, new[] { 0, 1, 1 }, new[] { 1, 1, 1 }
        };
        static readonly int[][] rtPatLong =
        {
            new[] { 1, 1, 1, 1, 0, 0, 0, 0 }, new[] { 0, 0, 1, 1, 1, 1, 0, 0 }, new[] { 1, 1, 1, 1, 1, 0, 0, 0 }, new[] { 1, 1, 1, 1, 1, 1, 1, 0 }
        };
        static readonly double[] rtCenter = { 2.0, 4.5, 2.5, 3.5 };           // centro della media, in trame

        /// <summary>Un blocco di audio dal vivo (RtBlock campioni a 16 bit). tSec: secondi del primo campione dall'inizio del periodo.
        /// Ritorna solo le righe nuove: lo stesso messaggio si ripete nel periodo solo se arriva piu' forte (come MSHV).</summary>
        public List<MsDecode> DecodeRealtime(short[] block, double tSec, MsDecodeOptions o)
        {
            lock (sync)
            {
                outList.Clear();
                if (block == null || block.Length < RtBlock) return new List<MsDecode>();
                o = o ?? new MsDecodeOptions();
                ApplyOptions(o);

                // SetDecode: media tolta. MSHV ha dal vivo campioni a 24 bit per 0,000390625: con 16 bit il fattore equivalente e' 0,1
                double sum = 0.0;
                for (int i = 0; i < RtBlock; i++) sum += block[i];
                int nave = (int)(sum / RtBlock);
                sum = 0.0;
                for (int i = 0; i < RtBlock; i++) { rtDat[i] = (block[i] - nave) * 0.1; sum += rtDat[i]; }
                double ave = sum / RtBlock, sq = 0.0;
                for (int i = 0; i < RtBlock; i++) { rtDat[i] -= ave; sq += rtDat[i] * rtDat[i]; }
                if (sq == 0.0) return new List<MsDecode>();

                msk_144_40_rtd(Math.Sqrt(sq / RtBlock), tSec, o.Deep);
                rtSec0 = tSec;
                return new List<MsDecode>(outList);
            }
        }

        void msk_144_40_rtd(double rms, double tsec, int ndepth)
        {
            if (rtFirst) { rtSec0 = tsec; rtNoise = -1.0; rtFirst = false; rtTimeLast = null; }
            if (rtTimeLast != s_time || tsec < rtSec0)
            {
                // periodo nuovo: riparte il controllo dei doppioni
                rtMsgLast = rtMsgLastSwl = "";
                rtSnrLast = rtSnrLastSwl = -99;
                rtTimeLast = s_time;
            }
            if (rms < 1.0) return;   // audio muto
            double fac = 1.0 / rms;
            for (int i = 0; i < RtBlock; i++) rtDat[i] *= fac;
            analytic_msk144_2(rtDat, RtBlock, RtFft, rtCdat, true, rtZap);

            // potenza di ognuna delle 8 trame del blocco
            double pmax = -99.0, pavg = 0.0;
            for (int i = 0; i < 8; i++)
            {
                double p = 0.0;
                for (int k = i * NSPM; k < (i + 1) * NSPM; k++) p += rtCdat[k].Real * rtCdat[k].Real + rtCdat[k].Imaginary * rtCdat[k].Imaginary;
                p *= rms * rms;
                pmax = Math.Max(pmax, p);
                pavg += p;
            }
            pavg /= 8.0;

            double fc = G_RxFreq, fest = 0.0, tdec = 0.0, t0 = 0.0;
            int np = 8 * NSPM, navg = 0;
            char ident = 'N';
            string msg = "";
            int ok = msk144spd(rtCdat, np, fc, ref msg, ref fest, ref tdec, ref ident, ref navg);
            if (ok == 0 && ShortMessages) ok = msk40spd(rtCdat, np, fc, ref msg, ref fest, ref tdec, ref ident, ref navg);
            if (ok > 0) t0 = tsec + tdec;
            else
            {
                // medie di 4, 5 e 7 trame: profondita' 1 nessuna (come MSHV di serie), 2 le due da 4, 3 tutte
                int npat = SingleFrames || ndepth <= 1 ? 0 : ndepth == 2 ? 2 : 4;
                for (int iavg = 0; iavg < npat && ok == 0; iavg++)
                {
                    int[] mask = rtPatLong[iavg];
                    int n = 0;
                    foreach (int m in mask) n += m;
                    if (!msksync(rtCdat, 8, G_DfTolerance, 10.0 / n, mask, fc, NSPM, out double f, out int pk0, out int pk1)) continue;
                    if (TryPeaks144(pk0, pk1, ref msg, ref ident))
                    {
                        ok = 1; navg = n; fest = f; ident = '^';
                        t0 = tsec + rtCenter[iavg] * NSPM / DEC_SAMPLE_RATE;
                    }
                }
            }

            if (ok == 0)
            {
                // nessuna decodifica: si aggiorna il rumore per i dB (lento a salire, svelto a scendere)
                if (rtNoise < 0.0 || pavg < rtNoise) rtNoise = pavg;
                else if (pavg > rtNoise) rtNoise = 0.9 * rtNoise + 0.1 * pavg;
                return;
            }

            double snr0 = rtNoise > 0.0 ? 10.0 * Math.Log10(Math.Max(0.000001, pmax / rtNoise - 1.0)) : 0.0;
            int nsnr = Math.Min(24, Math.Max(-8, (int)snr0));
            msk144signalquality(rtCt, rtSoft, msg, out int ncorrected, out double eye);
            if (ok == 1) RtPrint(msg, ref rtMsgLast, nsnr, ref rtSnrLast, tsec, fest, fc, t0, navg, ncorrected, eye, ident);
            else if (Swl)
            {
                // messaggi brevi di altri QSO: solo se gia' visti un'altra volta e non troppo deboli
                bool seen = update_recent_shmsgs(msg);
                if (seen && nsnr > -6) RtPrint(msg, ref rtMsgLastSwl, nsnr, ref rtSnrLastSwl, tsec, fest, fc, t0, navg, ncorrected, eye, ident);
            }
        }

        // print_rtd_decode_text
        void RtPrint(string msg, ref string last, int nsnr, ref int snrLast, double tsec, double fest, double fc, double t0, int navg, int ncorrected, double eye, char ident)
        {
            if (msg == last && nsnr <= snrLast && tsec >= rtSec0) return;
            last = msg; snrLast = nsnr;
            string text = ShortMessages ? PackUnpack77.Trimmed(msg) : msg;
            Emit(new[]
            {
                s_time, F1(t0), "", nsnr.ToString(), "", ((int)(fest - fc)).ToString(), text, navg.ToString(),
                ncorrected.ToString(), F1(eye), ident + " " + ((int)fest).ToString()
            });
        }

        bool update_recent_shmsgs(string msg)
        {
            for (int i = 0; i < recent_shmsgs.Length; i++) if (recent_shmsgs[i] == msg) return true;
            for (int i = recent_shmsgs.Length - 2; i >= 0; i--) recent_shmsgs[i + 1] = recent_shmsgs[i];
            recent_shmsgs[0] = msg;
            return false;
        }

        static void cshift2(Complex[] a, Complex[] b, int cou, int ish)
        {
            Array.Copy(b, ish, a, 0, cou - ish);
            if (ish > 0) Array.Copy(b, 0, a, cou - ish, ish);
        }

        // le tre posizioni attorno a un picco della sincronia: 0, -1, +1
        static int Dither(int pk, int k, int nspm) => k == 1 ? Math.Max(0, pk - 1) : k == 2 ? Math.Min(nspm - 1, pk + 1) : pk;

        bool TryPeaks144(int pk0, int pk1, ref string msg, ref char ident)
        {
            for (int ipk = 0; ipk < 2; ipk++)
                for (int k = 0; k < 3; k++)
                {
                    cshift2(rtCt, rtC, NSPM, Dither(ipk == 0 ? pk0 : pk1, k, NSPM));
                    if (msk144decodeframe(rtCt, rtSoft, ref msg, ref ident) > 0) return true;
                }
            return false;
        }

        // msk144_freq_search e msk144sync (nspm 864), msk40_freq_search e msk40sync (nspm 240): cerca la frequenza con la sincronia
        // migliore, lascia in rtC la trama media e da' i due picchi piu' alti. false: sincronia insufficiente.
        bool msksync(Complex[] cdat, int nframes, int ntol, double delf, int[] mask, double fc, int nspm, out double fest, out int pk0, out int pk1)
        {
            bool m144 = nspm == NSPM;
            Complex[] cb = m144 ? cb_msk144 : cbr_msk40;
            int navg = 0;
            for (int i = 0; i < nframes; i++) navg += mask[i];
            double fac = 1.0 / ((m144 ? 48.0 : 24.0) * Math.Sqrt(navg));
            int lim = (int)(ntol / delf);
            double xm = 0.0, bf = 0.0;
            for (int ifr = -lim; ifr < lim; ifr++)
            {
                double ferr = ifr * delf;
                tweak1(cdat, nframes * nspm, -(fc + ferr), rtShift, DEC_SAMPLE_RATE);
                Array.Clear(rtSum, 0, nspm);
                for (int i = 0; i < nframes; i++)
                    if (mask[i] == 1)
                        for (int z = 0, ib = i * nspm; z < nspm; z++) rtSum[z] += rtShift[ib + z];
                Array.Copy(rtSum, 0, rtSum2, 0, nspm);
                Array.Copy(rtSum, 0, rtSum2, nspm, nspm);
                double xb = 0.0;
                for (int ish = 0; ish < nspm; ish++)
                {
                    double re = 0.0, im = 0.0;
                    for (int i = 0; i < 42; i++)
                    {
                        // MSK144: le due parole di sincronia della trama (la seconda 335 campioni dopo, come MSHV); MSK40: una sola
                        Complex v = m144 ? rtSum2[ish + i] + rtSum2[ish + 335 + i] : rtSum2[ish + i];
                        re += v.Real * cb[i].Real + v.Imaginary * cb[i].Imaginary;
                        im += v.Imaginary * cb[i].Real - v.Real * cb[i].Imaginary;
                    }
                    double x = Math.Sqrt(re * re + im * im);
                    rtXcc[ish] = x;
                    if (x * fac > xb) xb = x * fac;
                }
                if (xb > xm)
                {
                    xm = xb; bf = ferr;
                    Array.Copy(rtSum, rtC, nspm);
                    Array.Copy(rtXcc, rtXccs, nspm);
                }
            }
            fest = fc + bf;
            pk0 = pk1 = 0;
            if (!(xm >= 1.3)) return false;
            pk0 = maxloc_da_beg_to_end(rtXccs, 0, nspm);
            for (int i = Math.Max(0, pk0 - 7), e = Math.Min(nspm - 1, pk0 + 7); i < e; i++) rtXccs[i] = 0.0;
            pk1 = maxloc_da_beg_to_end(rtXccs, 0, nspm);
            return true;
        }

        // Candidati di msk144spd e msk40spd: spettro del segnale al quadrato su finestre di una trama, a passi di un quarto.
        // Con i bordi dello spettro protetti come nella decodifica del periodo (PeakOffset). Ritorna il numero di candidati.
        int RtCandidates(Complex[] cbig, int n, int nspm, double thr, int ihlo, int ihhi, int illo, int ilhi, int i2000, int i4000,
                         double[] rcw, Complex[] tmp, int[] nstart, double[] ferrs, double[] snrs)
        {
            int step = nspm / 4, ntol = G_DfTolerance, cnt = 0;
            double df = DEC_SAMPLE_RATE / nspm;
            int nstep = Math.Min(rtDet.Length, (n - nspm) / step);
            for (int istp = 0; istp < nstep; istp++)
            {
                int ns = step * istp;
                for (int i = 0; i < nspm; i++) tmp[i] = Mul(cbig[ns + i], cbig[ns + i]);
                for (int i = 0; i < 12; i++) tmp[i] = Scale(tmp[i], rcw[i]);
                for (int i = 0; i < 12; i++) tmp[nspm - 12 + i] = Scale(tmp[nspm - 12 + i], rcw[11 - i]);
                four2a_c2c(tmp, nspm, -1);
                for (int i = 0; i < nspm; i++) rtTone[i] = tmp[i].Real * tmp[i].Real + tmp[i].Imaginary * tmp[i].Imaginary;

                int ihpk = maxloc_da_beg_to_end(rtTone, ihlo, ihhi);
                double ah = rtTone[ihpk], ahavp = 0.0;
                for (int i = ihlo; i < ihhi; i++) ahavp += rtTone[i];
                double trath = ah / ((ahavp - ah) / (ihhi - ihlo) + 0.01);
                int ilpk = maxloc_da_end_to_beg(rtTone, illo, ilhi);
                double al = rtTone[ilpk], alavp = 0.0;
                for (int i = illo; i < ilhi; i++) alavp += rtTone[i];
                double tratl = al / ((alavp - al) / (ilhi - illo) + 0.01);

                rtDet[istp] = Math.Max(ah, al);
                rtDet2[istp] = Math.Max(trath, tratl);
                rtFer[istp] = ah >= al ? (ihpk + PeakOffset(tmp, ihpk, nspm) - i4000) * df / 2.0
                                       : (ilpk + PeakOffset(tmp, ilpk, nspm) - i2000) * df / 2.0;
                cnt++;
            }
            if (cnt <= 0) return 0;
            indexx_msk(rtDet, 0, cnt - 1, rtIdx);
            double xmed = rtDet[rtIdx[cnt / 4]];
            if (!(xmed >= 0.0)) return 0;   // NaN
            if (xmed == 0.0) xmed = 1.0;
            for (int i = 0; i < cnt; i++) rtDet[i] /= xmed;

            int ndet = 0;
            for (int ip = 0; ip < RtMaxCand; ip++)
            {
                int il = maxloc_da_beg_to_end(rtDet, 0, cnt);
                if (rtDet[il] < thr) break;
                if (Math.Abs(rtFer[il]) <= ntol)
                {
                    nstart[ndet] = il * step + 2;
                    ferrs[ndet] = rtFer[il];
                    snrs[ndet] = 12.0 * Math.Log10(rtDet[il]) / 2.0 - 9.0;
                    ndet++;
                }
                rtDet[il] = 0.0;
            }
            if (ndet < 3)   // segnali lunghi (tropo, Es): la mediana e' gia' alta, si guarda il rapporto tono/fondo
                for (int ip = 0; ip < RtMaxCand - ndet; ip++)
                {
                    int il = maxloc_da_beg_to_end(rtDet2, 0, cnt);
                    if (rtDet2[il] < 12.0) break;
                    if (Math.Abs(rtFer[il]) <= ntol)
                    {
                        nstart[ndet] = il * step + 2;
                        ferrs[ndet] = rtFer[il];
                        snrs[ndet] = 12.0 * Math.Log10(rtDet2[il]) / 2.0 - 9.0;
                        ndet++;
                    }
                    rtDet2[il] = 0.0;
                }
            return ndet;
        }

        // ping brevi: trame singole e somme di 2-3 trame attorno a ogni candidato. 0 = niente, 1 = decodificato
        int msk144spd(Complex[] cbig, int n, double fc, ref string msg, ref double fret, ref double tret, ref char ident, ref int navg)
        {
            dftool_msk144(G_DfTolerance, fc, DEC_SAMPLE_RATE / NSPM);
            if (!dfok_msk144) return 0;
            int[] nstart = new int[RtMaxCand];
            double[] ferrs = new double[RtMaxCand], snrs = new double[RtMaxCand];
            int ndet = RtCandidates(cbig, n, NSPM, 2.6, ihlo_msk144, ihhi_msk144, illo_msk144, ilhi_msk144, i2000_msk144, i4000_msk144,
                                    rcw_msk144, rtTmp, nstart, ferrs, snrs);
            for (int ic = 0; ic < ndet; ic++)
            {
                int ib = Math.Min(Math.Max(0, nstart[ic] - NSPM), n - 3 * NSPM);
                Array.Copy(cbig, ib, rtFrames, 0, 3 * NSPM);
                foreach (int[] mask in rtPatShort)
                {
                    int na = mask[0] + mask[1] + mask[2];
                    if (SingleFrames && na > 1) continue;
                    if (!msksync(rtFrames, 3, 8, 2.0, mask, fc + ferrs[ic], NSPM, out double fest, out int pk0, out int pk1)) continue;
                    if (!TryPeaks144(pk0, pk1, ref msg, ref ident)) continue;
                    tret = (nstart[ic] + NSPM / 2) / DEC_SAMPLE_RATE;
                    fret = fest; navg = na;
                    return 1;
                }
            }
            return 0;
        }

        // messaggi brevi MSK40. 0 = niente, 1 = del mio QSO, 2 e 3 = di altri (SWL)
        int msk40spd(Complex[] cbig, int n, double fc, ref string msg, ref double fret, ref double tret, ref char ident, ref int navg)
        {
            const int NSPM40 = 240;
            dftool_msk40(G_DfTolerance, fc, DEC_SAMPLE_RATE / NSPM40);
            if (!dfok_msk40 || ihhi_msk40 >= NSPM40 || ilhi_msk40 >= NSPM40) return 0;
            int[] nstart = new int[RtMaxCand];
            double[] ferrs = new double[RtMaxCand], snrs = new double[RtMaxCand];
            int ndet = RtCandidates(cbig, n, NSPM40, 3.4, ihlo_msk40, ihhi_msk40, illo_msk40, ilhi_msk40, i2000_msk40, i4000_msk40,
                                    rcw_msk40, rtTmp40, nstart, ferrs, snrs);
            for (int ic = 0; ic < ndet; ic++)
            {
                int ib = Math.Min(Math.Max(0, nstart[ic] - NSPM40), n - 3 * NSPM40);
                Array.Copy(cbig, ib, rtFrames, 0, 3 * NSPM40);
                foreach (int[] mask in rtPatShort)
                {
                    int na = mask[0] + mask[1] + mask[2];
                    if (SingleFrames && na > 1) continue;
                    if (!msksync(rtFrames, 3, 29, 7.2, mask, fc + ferrs[ic], NSPM40, out double fest, out int pk0, out int pk1)) continue;
                    for (int ipk = 0; ipk < 2; ipk++)
                        for (int k = 0; k < 3; k++)
                        {
                            cshift2(rtCt, rtC, NSPM40, Dither(ipk == 0 ? pk0 : pk1, k, NSPM40));
                            int ok = msk40decodeframe(rtCt, rtSoft, snrs[ic], ref msg, ref ident);
                            if (ok <= 0) continue;
                            tret = (nstart[ic] + NSPM40 / 2) / DEC_SAMPLE_RATE;
                            fret = fest; navg = na;
                            return ok;
                        }
                }
            }
            return 0;
        }
    }
}
