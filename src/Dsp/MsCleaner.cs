// YA-PING - ZAP delle portanti e NB2 che risparmia i ping, per tutti i modi meteor scatter.
// Porting in C# di lib/nbm_mscleaner.cpp di NBMODES-IC8TEM (IC8TEM, GPLv3). Licenza GNU GPL v3 o successiva.
// - ZAP: le portanti fisse (birdie, spurie) fra 200 e 2800 Hz si riconoscono dallo spettro medio degli ultimi secondi e si
//   tolgono con filtri notch stretti, campione per campione; al massimo 4 portanti.
// - NB2: si azzerano solo gli impulsi brevi (fino a circa 8 ms) molto sopra il rumore; un ping (decine di ms) non si tocca.
// Si lavora a 12000 Hz su una copia dell'audio passata al display e ai decoder.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace YAPING.Dsp
{
    public sealed class MsCleaner
    {
        const double kFs = 12000.0;
        const int kFft = 2048;        // 5,9 Hz per bin
        const int kMaxCarriers = 4;

        sealed class Biquad
        {
            public double b0 = 1, b1, b2, a1, a2, z1, z2, f;
            public void Notch(double hz, double q)
            {
                f = hz;
                double w = 2 * Math.PI * hz / kFs, alpha = Math.Sin(w) / (2 * q), c = Math.Cos(w), a0 = 1 + alpha;
                b0 = 1 / a0; b1 = -2 * c / a0; b2 = 1 / a0; a1 = -2 * c / a0; a2 = (1 - alpha) / a0;
            }
            public double Run(double x)
            {
                double y = b0 * x + z1;
                z1 = b1 * x - a1 * y + z2;
                z2 = b2 * x - a2 * y;
                return y;
            }
            public Biquad Clone() => (Biquad)MemberwiseClone();
        }

        double[] avg = new double[kFft / 2];
        int[] persist = new int[kFft / 2];      // da quanti spettri il bin e' alto
        int frames;
        List<short> pending = new List<short>();
        List<Biquad> notches = new List<Biquad>();
        readonly Complex[] buf = new Complex[kFft];

        /// <summary>Portanti tolte nell'ultimo aggiornamento.</summary>
        public int LastCarriers { get; private set; }
        /// <summary>Campioni azzerati dal NB2 nell'ultimo blocco.</summary>
        public int Blanked { get; private set; }
        /// <summary>Frequenze delle portanti tolte (Hz).</summary>
        public double[] CarrierFreqs { get { var r = new double[notches.Count]; for (int i = 0; i < r.Length; i++) r[i] = notches[i].f; return r; } }

        public void Reset()
        {
            avg = new double[kFft / 2]; persist = new int[kFft / 2]; frames = 0; pending.Clear(); notches.Clear();
            LastCarriers = 0; Blanked = 0;
        }

        static double Median(List<double> v)
        {
            var s = v.ToArray(); Array.Sort(s); return s[s.Length / 2];
        }

        void UpdateCarriers()
        {
            // bin persistenti: almeno 18 dB sopra la mediana dello spettro medio, 200-2800 Hz
            int lo = (int)(200 / (kFs / kFft)), hi = (int)(2800 / (kFs / kFft));
            var band = new List<double>();
            for (int i = lo; i < hi; i++) band.Add(avg[i]);
            double med = Median(band) + 1e-12;
            var peaks = new List<(double v, int i)>();
            for (int i = lo + 1; i < hi - 1; ++i)
                if (avg[i] > 63.0 * med && avg[i] >= avg[i - 1] && avg[i] >= avg[i + 1]
                    && Math.Max(persist[i - 1], Math.Max(persist[i], persist[i + 1])) >= 12)   // fissa da ~2 s: non un ping
                    peaks.Add((avg[i], i));
            peaks.Sort((x, y) => { int c = y.v.CompareTo(x.v); return c != 0 ? c : y.i.CompareTo(x.i); });
            var freqs = new List<double>();
            foreach (var p in peaks)
            {
                int i = p.i;
                double a = avg[i - 1], b = avg[i], c = avg[i + 1];
                double d = (a - c) / (2 * (a - 2 * b + c) + 1e-12);
                double f = (i + Math.Max(-0.5, Math.Min(0.5, d))) * kFs / kFft;
                bool near = false;
                foreach (double g in freqs) near = near || Math.Abs(g - f) < 30;
                if (!near) freqs.Add(f);
                if (freqs.Count >= kMaxCarriers) break;
            }
            // tiene lo stato dei notch che restano (niente transitori), crea i nuovi
            var next = new List<Biquad>();
            foreach (double f in freqs)
            {
                Biquad n = null;
                foreach (var o in notches) if (Math.Abs(o.f - f) < 3) n = o.Clone();
                if (n == null) { n = new Biquad(); n.Notch(f, 40.0); }
                next.Add(n);
            }
            notches = next;
            LastCarriers = freqs.Count;
        }

        void Analyse(short[] x, int off, int n)
        {
            for (int i = 0; i < n; i++) pending.Add(x[off + i]);
            var pw = new double[kFft / 2];
            while (pending.Count >= kFft)
            {
                for (int i = 0; i < kFft; ++i)
                    buf[i] = pending[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (kFft - 1)));
                FftPlan.Get(kFft).Transform(buf, -1);
                double k = frames < 8 ? 1.0 / (frames + 1) : 0.08;   // ~ media sugli ultimi 2-3 s
                for (int i = 0; i < kFft / 2; ++i)
                {
                    double re = buf[i].Real, im = buf[i].Imaginary;
                    pw[i] = re * re + im * im;
                    avg[i] += k * (pw[i] - avg[i]);
                }
                var band = new List<double>(443);
                for (int i = 34; i < 477; i++) band.Add(pw[i]);     // 200-2800 Hz
                double med = Median(band) + 1e-12;
                for (int i = 0; i < kFft / 2; ++i)
                    persist[i] = pw[i] > 63.0 * med ? Math.Min(persist[i] + 1, 16) : Math.Max(persist[i] - 2, 0);
                ++frames;
                pending.RemoveRange(0, kFft);
                if (frames >= 4) UpdateCarriers();
            }
        }

        // NB2: blocchi da 16 campioni (1,3 ms); azzera le corse sopra 8x la mediana lunghe al massimo 6 blocchi (8 ms),
        // con un blocco di margine per parte
        static int Blank(short[] y, int off, int n)
        {
            const int B = 16; int nb = n / B;
            if (nb < 8) return 0;
            var rms = new double[nb];
            for (int b = 0; b < nb; ++b)
            {
                double s = 0;
                for (int i = 0; i < B; ++i) { double v = y[off + b * B + i]; s += v * v; }
                rms[b] = Math.Sqrt(s / B);
            }
            var sorted = (double[])rms.Clone(); Array.Sort(sorted);
            double thr = 8.0 * (sorted[nb / 2] + 1.0);
            int zeroed = 0;
            for (int b = 0; b < nb;)
            {
                if (rms[b] <= thr) { ++b; continue; }
                int e = b;
                while (e < nb && rms[e] > thr) ++e;
                if (e - b <= 6)
                {
                    int from = Math.Max(0, (b - 1) * B), to = Math.Min(n, (e + 1) * B);
                    Array.Clear(y, off + from, to - from);
                    zeroed += to - from;
                }
                b = e;
            }
            return zeroed;
        }

        /// <summary>Pulisce y[off..off+n) sul posto (12000 Hz). Prima lo ZAP (le portanti alzerebbero la soglia del NB), poi il NB2.</summary>
        public void Process(short[] y, int off, int n, bool zap, bool nb)
        {
            if (n <= 0) return;
            if (zap)
            {
                Analyse(y, off, n);
                if (notches.Count > 0)
                    for (int i = 0; i < n; ++i)
                    {
                        double v = y[off + i];
                        foreach (var q in notches) v = q.Run(v);
                        y[off + i] = (short)Math.Max(-32767.0, Math.Min(32767.0, Math.Round(v, MidpointRounding.AwayFromZero)));
                    }
            }
            Blanked = nb ? Blank(y, off, n) : 0;
        }

        /// <summary>Un periodo intero con uno stato separato, a blocchi di 3584 campioni come NBMODES (nbm_mscleaner_process_once).</summary>
        public static short[] ProcessOnce(short[] x, bool zap, bool nb)
        {
            var y = (short[])x.Clone();
            if (!zap && !nb) return y;
            var c = new MsCleaner();
            for (int i = 0; i < y.Length; i += 3584) c.Process(y, i, Math.Min(3584, y.Length - i), zap, nb);
            return y;
        }
    }
}
