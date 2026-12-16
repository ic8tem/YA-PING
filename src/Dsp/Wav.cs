// YA-PING - lettura dei WAV mono 16 bit e ricampionamento 12000 -> 11025 Hz (come nbm::MshvEngine di NBMODES)
// Licenza GNU GPL v3 o successiva.
using System;
using System.IO;

namespace YAPING.Dsp
{
    public static class Wav
    {
        public static short[] Read(string path, out int rate)
        {
            byte[] b = File.ReadAllBytes(path);
            rate = BitConverter.ToInt32(b, 24);
            int ch = BitConverter.ToInt16(b, 22);
            // cerca il blocco "data"
            int p = 12, start = 44, len = b.Length - 44;
            while (p + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                int sz = BitConverter.ToInt32(b, p + 4);
                if (id == "data") { start = p + 8; len = Math.Min(sz, b.Length - start); break; }
                p += 8 + sz + (sz & 1);
            }
            int n = len / 2 / Math.Max(1, ch);
            short[] s = new short[n];
            for (int i = 0; i < n; i++) s[i] = BitConverter.ToInt16(b, start + i * 2 * ch);
            return s;
        }

        public static void Write(string path, short[] s, int rate)
        {
            using var f = new BinaryWriter(File.Create(path));
            f.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); f.Write(36 + s.Length * 2);
            f.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); f.Write(16); f.Write((short)1); f.Write((short)1);
            f.Write(rate); f.Write(rate * 2); f.Write((short)2); f.Write((short)16);
            f.Write(System.Text.Encoding.ASCII.GetBytes("data")); f.Write(s.Length * 2);
            foreach (short v in s) f.Write(v);
        }

        /// <summary>Campioni pronti per un decoder: a 11025 Hz si ricampiona dai 12000 Hz (sinc finestrato, taglio 5 kHz).</summary>
        public static int[] ReadForDecoder(string path, int decoderRate)
        {
            short[] s = Read(path, out int rate);
            if (rate == 12000 && decoderRate == 11025) return Resample12kTo11025(s, s.Length);
            int[] r = new int[s.Length];
            for (int i = 0; i < s.Length; i++) r[i] = s[i];
            return r;
        }

        public static int[] Resample12kTo11025(short[] x, int n)
        {
            double ratio = 12000.0 / 11025.0, fc = 5000.0 / 12000.0;
            int m = (int)(n / ratio), half = 32;
            int[] y = new int[m];
            for (int k = 0; k < m; ++k)
            {
                double t = k * ratio;
                int c = (int)t;
                double s = 0, w = 0;
                for (int i = c - half + 1; i <= c + half; ++i)
                {
                    if (i < 0 || i >= n) continue;
                    double d = t - i;
                    double sinc = Math.Abs(d) < 1e-9 ? 2 * fc : Math.Sin(2 * Math.PI * fc * d) / (Math.PI * d);
                    double win = 0.5 + 0.5 * Math.Cos(Math.PI * d / half);
                    s += x[i] * sinc * win;
                    w += sinc * win;
                }
                y[k] = (int)Math.Round(w != 0 ? s / w : 0, MidpointRounding.AwayFromZero);
            }
            return y;
        }
    }
}
