// YA-PING - ricezione: periodi allineati all'orologio UTC, ZAP e NB2, spettro per il display dei ping, decodifica a fine periodo
// in un thread a bassa priorita' e, in MSK144, anche in tempo reale (blocchi di 0,6 s ogni 0,3 s, in un thread suo). Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using YAMS;
using YAPING.Dsp;

namespace YAPING
{
    /// <summary>Colonna dello spettro per il display: potenza (dB) dei bin 0..2800 Hz e livello del passa-banda.</summary>
    public sealed class SpecColumn
    {
        public double T;          // secondi dall'inizio del periodo
        public float[] Db;        // dB per bin (FFT 1024 a 12000 Hz: 11,7 Hz per bin), bin 0..SpecBins-1
        public double PowerDb;    // potenza 300-2700 Hz sopra il rumore (dB)
        public double RawDb;      // potenza 300-2700 Hz (dB assoluti)
        public DateTime Period;   // inizio del periodo a cui appartiene (audio dal vivo)
    }

    public sealed class RxEngine
    {
        public const int Fs = 12000, Nfft = 1024, Hop = 512, SpecBins = 240;   // 240 bin = 2812 Hz
        public MsMode Mode = MsMode.MSK144;
        public int PeriodSec = 30;
        public bool Zap, Nb2;
        public bool Monitor = true;
        public bool Realtime;                                                    // «Tempo reale» (solo MSK144)
        public DateTime SkipDecode = DateTime.MinValue;                          // periodo in cui si e' trasmesso: non si decodifica                                              // «Decodifica tutto»: decodifica a fine periodo
        public MsDecodeOptions Options = new MsDecodeOptions();

        public event Action<SpecColumn> Column;                                 // dal thread dell'audio
        public event Action<DateTime> PeriodStart;                               // dal thread dell'audio
        public event Action<DateTime, MsMode, List<MsDecode>, double, bool> Decoded;   // dal thread di decodifica (ms impiegati, clic su un ping)
        public event Action<DateTime, short[]> PeriodDone;                       // dal thread dell'audio: campioni del periodo appena chiuso
        public event Action<string> Status;
        public event Action<DateTime, List<MsDecode>> DecodedRealtime;           // dal thread del tempo reale: solo quando ci sono righe

        readonly MsCleaner cleaner = new MsCleaner();
        short[] period = new short[Fs * 30];
        int count;
        DateTime periodStartUtc = DateTime.MinValue;
        readonly short[] hopBuf = new short[Nfft];
        int hopFill;
        double noiseDb = double.NaN;
        readonly double[] win = MakeHann();
        readonly object decLock = new object();
        readonly Dictionary<MsMode, IMsDecoder> decoders = new Dictionary<MsMode, IMsDecoder>();
        public double Level { get; private set; }                                // livello audio in dB (rms)
        public bool Busy { get; private set; }

        static double[] MakeHann() { var w = new double[Nfft]; for (int i = 0; i < Nfft; i++) w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Nfft); return w; }

        public void ResetCleaner() { lock (cleaner) cleaner.Reset(); }

        /// <summary>Campioni dal vivo a 12000 Hz.</summary>
        public void Feed(short[] x)
        {
            DateTime now = DateTime.UtcNow;
            DateTime ps = PeriodOf(now);
            if (ps != periodStartUtc)
            {
                if (periodStartUtc != DateTime.MinValue && count > Fs * 2)
                {
                    if (count > rtNext - Msk144Step && count >= Msk144Block) QueueRealtime(count - Msk144Block);   // coda del periodo
                    var snap = Snapshot();
                    PeriodDone?.Invoke(periodStartUtc, snap);
                    if (Monitor && periodStartUtc != SkipDecode) StartDecode(periodStartUtc, snap, Mode);
                }
                periodStartUtc = ps;
                count = (int)Math.Min(Fs * PeriodSec, Math.Max(0, (now - ps).TotalSeconds * Fs - x.Length));
                if (period.Length < Fs * PeriodSec) period = new short[Fs * PeriodSec];
                Array.Clear(period, 0, count);
                // primo blocco: tutto dentro l'audio vero (a programma avviato a meta' periodo l'inizio e' a zero)
                rtNext = Msk144Block;
                while (rtNext - Msk144Block < count - Fs / 10) rtNext += Msk144Step;
                hopFill = 0;
                PeriodStart?.Invoke(ps);
            }
            var y = (short[])x.Clone();
            if (Zap || Nb2) lock (cleaner) cleaner.Process(y, 0, y.Length, Zap, Nb2);
            double sq = 0;
            for (int i = 0; i < y.Length; i++) sq += (double)x[i] * x[i];
            Level = 10 * Math.Log10(sq / Math.Max(1, y.Length) + 1e-3);
            int n = Math.Min(y.Length, period.Length - count);
            if (n > 0) { Array.Copy(y, 0, period, count, n); count += n; }
            while (count >= rtNext) { QueueRealtime(rtNext - Msk144Block); rtNext += Msk144Step; }
            Spectrum(y, (double)(count - y.Length) / Fs);
        }

        // ------------------------------------------------------------------ MSK144 in tempo reale
        const int Msk144Block = YAPING.Dsp.Msk144.Msk144Decoder.RtBlock, Msk144Step = YAPING.Dsp.Msk144.Msk144Decoder.RtStep;
        int rtNext = Msk144Block;                                                // campione del periodo a cui parte il prossimo blocco
        BlockingCollection<(DateTime Start, short[] S, double T, MsDecodeOptions Opt)> rtQueue;

        void QueueRealtime(int a)
        {
            if (!Realtime || Mode != MsMode.MSK144 || periodStartUtc == SkipDecode) return;
            if (rtQueue == null)
            {
                rtQueue = new BlockingCollection<(DateTime, short[], double, MsDecodeOptions)>(6);
                new Thread(RealtimeLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "tempo reale" }.Start();
            }
            var s = new short[Msk144Block];
            Array.Copy(period, a, s, 0, s.Length);
            var o = Options.Clone();
            o.Time = periodStartUtc.ToString("HHmmss");
            // PC lento: il blocco si salta (il periodo intero si decodifica comunque alla fine), l'audio non aspetta mai
            if (!rtQueue.TryAdd((periodStartUtc, s, (double)a / Fs, o))) Status?.Invoke(Lang.T("Tempo reale: il PC non tiene il passo, blocco saltato"));
        }

        void RealtimeLoop()
        {
            // decoder suo: la decodifica del periodo intero non lo ferma
            var d = new YAPING.Dsp.Msk144.Msk144Decoder();
            foreach (var b in rtQueue.GetConsumingEnumerable())
            {
                if (!Realtime || b.Start == SkipDecode) continue;
                try
                {
                    d.ShortMessages = b.Opt.MskShort; d.Swl = b.Opt.MskSwl;
                    var res = d.DecodeRealtime(b.S, b.T, b.Opt);
                    if (res.Count > 0) DecodedRealtime?.Invoke(b.Start, res);
                }
                catch (Exception ex) { Status?.Invoke(Lang.F("errore del tempo reale: {0}", ex.Message)); }
            }
        }

        public DateTime PeriodOf(DateTime utc)
        {
            long t = (long)Math.Floor((utc - DateTime.UnixEpoch).TotalSeconds);
            return DateTime.UnixEpoch.AddSeconds(t - t % PeriodSec);
        }

        /// <summary>Clic su un ping (come MSHV): si decodifica solo la finestra attorno al clic, il resto del periodo a zero.</summary>
        public void StartPick(DateTime start, short[] s12k, MsMode mode, double tSec, bool wide)
        {
            if (s12k == null || s12k.Length == 0) return;
            double half = wide ? 1.2 : 0.6;
            int a = Math.Max(0, (int)((tSec - half) * Fs)), b = Math.Min(s12k.Length, (int)((tSec + half) * Fs));
            if (b - a < Fs / 4) return;
            // come MSHV: al decoder va solo il pezzo attorno al clic; il tempo delle righe si riporta poi al periodo intero
            var w = new short[b - a];
            Array.Copy(s12k, a, w, 0, b - a);
            StartDecode(start, w, mode, false, null, true, (double)a / Fs);
        }

        short[] Snapshot() { var s = new short[count]; Array.Copy(period, s, count); return s; }

        void Spectrum(short[] y, double t0)
        {
            int i = 0;
            while (i < y.Length)
            {
                int k = Math.Min(Hop, y.Length - i);
                // finestra scorrevole: ultimi Nfft campioni
                Array.Copy(hopBuf, k, hopBuf, 0, Nfft - k);
                Array.Copy(y, i, hopBuf, Nfft - k, k);
                i += k; hopFill += k;
                if (hopFill >= Hop) { hopFill = 0; var col = MakeColumn(hopBuf, t0 + (double)i / Fs); col.Period = periodStartUtc; Column?.Invoke(col); }
            }
        }

        SpecColumn MakeColumn(short[] b, double t)
        {
            var c = new Complex[Nfft];
            for (int i = 0; i < Nfft; i++) c[i] = b[i] * win[i];
            FftPlan.Get(Nfft).Transform(c, -1);
            var db = new float[SpecBins];
            double band = 0; int lo = 26, hi = 230;   // 300-2700 Hz
            for (int k = 0; k < SpecBins; k++)
            {
                double p = c[k].Real * c[k].Real + c[k].Imaginary * c[k].Imaginary;
                db[k] = (float)(10 * Math.Log10(p + 1e-6));
                if (k >= lo && k < hi) band += p;
            }
            double pdb = 10 * Math.Log10(band / (hi - lo) + 1e-6);
            // rumore: media lenta che segue in fretta verso il basso
            if (double.IsNaN(noiseDb)) noiseDb = pdb;
            else noiseDb = pdb < noiseDb ? noiseDb + 0.2 * (pdb - noiseDb) : noiseDb + (pdb > noiseDb + 10 ? 0.1 : 0.005) * (pdb - noiseDb);
            return new SpecColumn { T = t, Db = db, PowerDb = pdb - noiseDb, RawDb = pdb };
        }

        /// <summary>Spettro di un periodo intero (WAV aperto): colonne per il display.</summary>
        public List<SpecColumn> SpectrumOf(short[] s)
        {
            var l = new List<SpecColumn>();
            noiseDb = double.NaN;
            var b = new short[Nfft];
            for (int i = 0; i + Nfft <= s.Length; i += Hop)
            {
                Array.Copy(s, i, b, 0, Nfft);
                l.Add(MakeColumn(b, (double)(i + Nfft) / Fs));
            }
            // periodo intero: rumore = mediana della potenza del periodo
            var r = new List<double>(); foreach (var c in l) r.Add(c.RawDb); r.Sort();
            if (r.Count > 0) foreach (var c in l) c.PowerDb = c.RawDb - r[r.Count / 2];
            return l;
        }

        IMsDecoder DecoderFor(MsMode m)
        {
            lock (decoders)
            {
                if (!decoders.TryGetValue(m, out var d)) { d = MsDecoders.Create(m); decoders[m] = d; }
                return d;
            }
        }

        /// <summary>Decodifica in un thread a bassa priorita' (mai due insieme: un periodo in coda si salta se il precedente e' ancora in corso).</summary>
        public void StartDecode(DateTime start, short[] s12k, MsMode mode, bool applyCleaning = false, short[] orig11025 = null, bool pick = false, double tOffset = 0)
        {
            if (Busy) { Status?.Invoke(Lang.T("decodifica precedente ancora in corso: periodo saltato")); return; }
            Busy = true;
            var opt = Options;
            opt.Time = start.ToString("HHmmss");
            opt.Period = PeriodSec;
            bool zap = Zap, nb = Nb2;
            var th = new Thread(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                List<MsDecode> res = new List<MsDecode>();
                try
                {
                    short[] a = applyCleaning ? MsCleaner.ProcessOnce(s12k, zap, nb) : s12k;
                    IMsDecoder d = DecoderFor(mode);
                    if (d == null) Status?.Invoke(Lang.F("decoder {0} non presente in questa compilazione", mode));
                    else
                    {
                        int[] raw;
                        if (d.SampleRate == 11025 && orig11025 != null) { raw = new int[orig11025.Length]; for (int i = 0; i < raw.Length; i++) raw[i] = orig11025[i]; }
                        else if (d.SampleRate == 11025) raw = Wav.Resample12kTo11025(a, a.Length);
                        else { raw = new int[a.Length]; for (int i = 0; i < a.Length; i++) raw[i] = a[i]; }
                        if (mode == MsMode.JT6M) YAPING.Dsp.IscatJt6m.Jt6mLevel.Normalize(raw); // come NBMODES: livello JT6M sempre normalizzato
                        if (d is YAPING.Dsp.Msk144.Msk144Decoder mk) { mk.ShortMessages = opt.MskShort; mk.Swl = opt.MskSwl; }
                        lock (decLock) res = d.Decode(raw, opt) ?? res;
                        if (tOffset > 0)
                        {
                            int ti = mode == MsMode.ISCAT ? 3 : 1;   // colonna del tempo nelle righe di MSHV
                            foreach (var x in res)
                                if (x.Columns != null && ti < x.Columns.Length && double.TryParse(x.Columns[ti], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double tt))
                                    x.Columns[ti] = (tt + tOffset).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                        }
                    }
                }
                catch (Exception ex) { Status?.Invoke(Lang.F("errore del decoder {0}: {1}", mode, ex.Message)); }
                finally { Busy = false; }
                Decoded?.Invoke(start, mode, res, sw.Elapsed.TotalMilliseconds, pick);
            })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "decodifica" };
            th.Start();
        }
    }
}
