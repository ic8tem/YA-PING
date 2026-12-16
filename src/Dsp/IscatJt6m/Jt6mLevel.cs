// YA-PING - porting in C# di widgets/NbmJt6mLevel.hpp di NBMODES-IC8TEM (livello del rumore per decoder6m di MSHV,
// Hrisimir Hristov LZ2HV, GPLv3). Licenza GNU GPL v3 o successiva.
// decoder6m dipende dal livello dell'audio: prima del decoder il periodo si porta a un rumore fisso (RMS 1.5e5).
// In NBMODES (MshvEngine::decodePeriod) si applica sempre in JT6M, dopo il ricampionamento a 11025 Hz.
using System;
using System.Collections.Generic;

namespace YAPING.Dsp.IscatJt6m
{
    public static class Jt6mLevel
    {
        public const double NoiseTarget = 1.5e5;   // RMS del rumore all'ingresso di decoder6m

        /// <summary>RMS del rumore: percentile 20 dell'RMS dei blocchi da 512 campioni non muti (0 se corto o muto).</summary>
        public static double NoiseRms(int[] x, int n = -1)
        {
            if (n < 0) n = x.Length;
            var r = new List<double>();
            for (int i = 0; i + 512 <= n; i += 512)
            {
                double s = 0;
                for (int k = i; k < i + 512; ++k) s += (double)x[k] * x[k];
                double rms = Math.Sqrt(s / 512);
                if (rms >= 1) r.Add(rms);
            }
            if (r.Count < 8) return 0;
            r.Sort();   // nth_element: stesso valore
            return r[r.Count / 5];
        }

        /// <summary>Porta il rumore a NoiseTarget, sul posto. noise &gt;= 0: rumore misurato altrove. Torna il guadagno.</summary>
        public static double Normalize(int[] raw, double noise = -1)
        {
            double n = noise >= 0 ? noise : NoiseRms(raw);
            if (n < 1) return 1;
            double g = NoiseTarget / n;
            for (int i = 0; i < raw.Length; i++)
            {
                double y = raw[i] * g;
                raw[i] = (int)Math.Max(-1.0e9, Math.Min(1.0e9, y));
            }
            return g;
        }
    }
}
