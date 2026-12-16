// YA-PING - decodifica senza finestra: YA-PING --decodifica <MSK144|FSK441|JTMS|ISCAT|ISCAT-B|JT6M> [--zap] [--nb2] file.wav ...
// Stampa «FILE<TAB>colonne | ...» come tools/mshv_ms/ms_ndecode.cpp di NBMODES. Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using YAPING.Dsp;

namespace YAPING
{
    public static class ConsoleDecode
    {
        public static int Run(string[] a, int i)
        {
            string ms = a[i].ToUpperInvariant();
            var opt = new MsDecodeOptions { Time = "120000" };
            if (ms == "ISCAT-B") { ms = "ISCAT"; opt.IscatSubmode = 'B'; }
            if (ms == "ISCAT-A") ms = "ISCAT";
            if (!Enum.TryParse(ms, true, out MsMode m)) { Console.Error.WriteLine("modo sconosciuto: " + a[i]); return 2; }
            bool zap = false, nb = false, norm = false; double clic = -1, clicOff = 0; bool largo = false;
            var files = new List<string>();
            for (int k = i + 1; k < a.Length; k++)
            {
                if (a[k] == "--zap") zap = true; else if (a[k] == "--nb2") nb = true; else if (a[k] == "--norma") norm = true;
                else if (a[k] == "--clic" && k + 1 < a.Length) double.TryParse(a[++k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out clic);
                else if (a[k] == "--largo") largo = true;
                else if (!a[k].StartsWith("--")) files.Add(a[k]);
            }
            opt.Zap = opt.MskZap = zap; opt.MskNoiseBlanker = nb ? 1 : 0;
            IMsDecoder d = MsDecoders.Create(m);
            if (d == null) { Console.Error.WriteLine("decoder " + m + " assente"); return 3; }
            foreach (string f in files)
            {
                short[] s = Wav.Read(f, out int rate);
                if (zap || nb) { if (rate != 12000) Console.Error.WriteLine("ZAP/NB2: il WAV deve essere a 12000 Hz"); else s = MsCleaner.ProcessOnce(s, zap, nb); }
                if (clic >= 0)
                {
                    // come il clic sul display: solo la finestra attorno al ping, il resto a zero
                    double half = largo ? 1.2 : 0.6; int fs = rate;
                    int a0 = Math.Max(0, (int)((clic - half) * fs)), b0 = Math.Min(s.Length, (int)((clic + half) * fs));
                    var w = new short[Math.Max(0, b0 - a0)]; if (b0 > a0) Array.Copy(s, a0, w, 0, b0 - a0); s = w;
                    clicOff = a0 / (double)fs;
                }
                int[] raw;
                if (rate == 12000 && d.SampleRate == 11025) raw = Wav.Resample12kTo11025(s, s.Length);
                else { raw = new int[s.Length]; for (int k = 0; k < s.Length; k++) raw[k] = s[k]; }
                if (norm && m == MsMode.JT6M) YAPING.Dsp.IscatJt6m.Jt6mLevel.Normalize(raw);
                Console.WriteLine(f + "\t#");
                foreach (var r in d.Decode(raw, opt))
                {
                    int ti = m == MsMode.ISCAT ? 3 : 1;
                    if (clicOff > 0 && r.Columns != null && ti < r.Columns.Length && double.TryParse(r.Columns[ti], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double tt))
                        r.Columns[ti] = (tt + clicOff).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                    Console.WriteLine(f + "\t" + r);
                }
            }
            return 0;
        }
    }
}
