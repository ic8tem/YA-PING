// YA-PING - display dei ping (bozzetto A): in alto la potenza nel passa-banda con le etichette dei ping decodificati,
// sotto lo spettro (tempo in orizzontale, frequenza in verticale), in basso i secondi del periodo.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace YAPING
{
    public sealed class PingDisplay : Control
    {
        public int PeriodSec = 30;
        public double FLow = 200, FHigh = 2800;
        public double MarkHz = 1500;           // frequenza di ricezione (riga sottile)
        const int W = 1200, H = 160;            // risoluzione interna dello spettro
        WriteableBitmap bmp;
        readonly uint[] pixels = new uint[W * H];
        readonly List<(double t, double db)> trace = new List<(double, double)>();
        readonly List<(double t, string text)> labels = new List<(double, string)>();
        double floorDb = double.NaN;
        public string Caption = "";             // scritta in alto a sinistra (es. WAV aperto)
        // in trasmissione (bozzetto approvato, vista #tx): display velato con il messaggio in onda e i secondi che mancano
        public string TxMsg, TxInfo;

        public PingDisplay() { ClipToBounds = true; }

        public void Clear()
        {
            Array.Clear(pixels, 0, pixels.Length);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Col(0);
            trace.Clear(); labels.Clear(); fixedFloor = false;
            Upload(); InvalidateVisual();
        }

        /// <summary>Fondo fisso (periodo intero gia' noto, WAV): mediana delle mediane delle colonne.</summary>
        public void SetFloor(List<SpecColumn> cols)
        {
            var m = new List<double>();
            foreach (var c in cols) { var s = (float[])c.Db.Clone(); Array.Sort(s); m.Add(s[s.Length / 2]); }
            if (m.Count == 0) return;
            m.Sort(); floorDb = m[m.Count / 2]; fixedFloor = true;
        }
        bool fixedFloor;

        public void AddLabel(double t, string text) { labels.Add((t, text)); InvalidateVisual(); }

        public void AddColumn(SpecColumn c)
        {
            int x0 = (int)Math.Floor((c.T - (double)RxEngine.Hop / RxEngine.Fs) / PeriodSec * W), x1 = (int)Math.Ceiling(c.T / PeriodSec * W);
            x0 = Math.Max(0, x0); x1 = Math.Min(W, Math.Max(x0 + 1, x1));
            if (x0 >= W) return;
            // livello di fondo: mediana della colonna, seguita lentamente
            var s = (float[])c.Db.Clone(); Array.Sort(s);
            double med = s[s.Length / 2];
            // segue in fretta verso l'alto quando e' molto sotto (inizio, silenzio prima del segnale), lentamente altrimenti
            if (!fixedFloor) floorDb = double.IsNaN(floorDb) || med < -50 && floorDb < -50 ? med : floorDb + (med > floorDb + 6 ? 0.3 : 0.05) * (med - floorDb);
            double binHz = (double)RxEngine.Fs / RxEngine.Nfft;
            for (int y = 0; y < H; y++)
            {
                double f = FHigh - (FHigh - FLow) * (y + 0.5) / H;
                int k = Math.Min(c.Db.Length - 1, Math.Max(0, (int)(f / binHz)));
                double v = (c.Db[k] - floorDb - 2) / 22.0;   // da 2 a 24 dB sopra il fondo
                uint px = Col(v);
                for (int x = x0; x < x1; x++) pixels[y * W + x] = px;
            }
            trace.Add((c.T, c.PowerDb));
        }

        public void Flush() { Upload(); InvalidateVisual(); }

        // tavolozza simile al bozzetto: blu notte, blu, azzurro, verde, giallo
        static uint Col(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            double[][] st = { new[] { 0.0, 22, 18, 64 }, new[] { 0.35, 30, 40, 140 }, new[] { 0.6, 20, 160, 210 }, new[] { 0.8, 60, 210, 90 }, new[] { 1.0, 250, 230, 90 } };
            int i = 1; while (i < st.Length - 1 && v > st[i][0]) i++;
            double t = (v - st[i - 1][0]) / (st[i][0] - st[i - 1][0]);
            byte r = (byte)(st[i - 1][1] + t * (st[i][1] - st[i - 1][1])), g = (byte)(st[i - 1][2] + t * (st[i][2] - st[i - 1][2])), b = (byte)(st[i - 1][3] + t * (st[i][3] - st[i - 1][3]));
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;   // BGRA in memoria little endian
        }

        void Upload()
        {
            if (bmp == null) bmp = new WriteableBitmap(new PixelSize(W, H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var fb = bmp.Lock())
            {
                unsafe
                {
                    uint* p = (uint*)fb.Address;
                    int stride = fb.RowBytes / 4;
                    for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) p[y * stride + x] = pixels[y * W + x];
                }
            }
        }

        public override void Render(DrawingContext dc)
        {
            var r = Bounds;
            double w = r.Width, h = r.Height;
            if (w < 10 || h < 30) return;
            double traceH = Math.Round(h * 0.28), axisH = 18, specH = h - traceH - axisH;
            dc.FillRectangle(PingTheme.B(PingTheme.Back), new Rect(0, 0, w, h));
            // potenza
            if (trace.Count > 1)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    bool first = true;
                    foreach (var p in trace)
                    {
                        double x = p.t / PeriodSec * w;
                        double y = traceH - 4 - Math.Max(0, Math.Min(traceH - 22, (p.db + 1) * (traceH - 22) / 16.0));
                        if (first) { c.BeginFigure(new Point(x, y), false); first = false; } else c.LineTo(new Point(x, y));
                    }
                }
                dc.DrawGeometry(null, new Pen(PingTheme.B(PingTheme.Trace), 1), g);
            }
            var lf = new Typeface(PingTheme.Font);
            foreach (var l in labels)
            {
                var ft = new FormattedText(l.text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, lf, 12, PingTheme.B(PingTheme.Fore));
                double x = Math.Min(w - ft.Width - 2, Math.Max(2, l.t / PeriodSec * w + 4));
                dc.DrawText(ft, new Point(x, x < 290 ? 30 : 3)); // a sinistra in alto ci sono ZAP, NB2 e i pulsanti
            }
            // spettro
            if (bmp == null) Clear();
            dc.DrawImage(bmp, new Rect(0, 0, W, H), new Rect(0, traceH, w, specH));
            if (!string.IsNullOrEmpty(Caption))
            {
                var ft = new FormattedText(Caption, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, lf, 11, PingTheme.B(PingTheme.Muted));
                var bg = new Rect(w - ft.Width - 10, traceH + 2, ft.Width + 8, ft.Height + 2);
                dc.FillRectangle(PingTheme.B(PingTheme.Back), bg);
                dc.DrawText(ft, new Point(w - ft.Width - 6, traceH + 3));
            }
            double ym = traceH + specH * (FHigh - MarkHz) / (FHigh - FLow);
            dc.DrawLine(new Pen(PingTheme.B(Color.FromArgb(70, 255, 255, 255)), 1), new Point(0, ym), new Point(6, ym));
            // asse dei secondi
            var tb = PingTheme.B(PingTheme.Muted);
            for (int s = 0; s < PeriodSec; s++)
            {
                double x = s * w / PeriodSec;
                bool lab = PeriodSec <= 15 || s % 2 == 0;
                if (!lab) continue;
                var ft = new FormattedText(s + " s", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, lf, 11, tb);
                dc.DrawText(ft, new Point(x + 3, traceH + specH + 2));
            }
            if (TxMsg != null)
            {
                dc.FillRectangle(new ImmutableSolidColorBrush(Color.FromArgb(200, 11, 9, 32)), new Rect(0, 0, w, h));
                var bf = new Typeface(PingTheme.Font, FontStyle.Normal, FontWeight.SemiBold);
                var t1 = new FormattedText("In trasmissione", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bf, h < 200 ? 17 : 20, PingTheme.B(Color.Parse("#FF6B6B")));
                var t2 = new FormattedText(TxMsg, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(PingTheme.Mono), h < 200 ? 19 : 22, Brushes.White);
                var t3 = new FormattedText(TxInfo ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, lf, 13, PingTheme.B(Color.Parse("#B3ADD6")));
                double tot = t1.Height + t2.Height + t3.Height + 12, y0 = (h - tot) / 2;
                dc.DrawText(t1, new Point((w - t1.Width) / 2, y0));
                dc.DrawText(t2, new Point((w - t2.Width) / 2, y0 + t1.Height + 6));
                dc.DrawText(t3, new Point((w - t3.Width) / 2, y0 + t1.Height + t2.Height + 12));
            }
        }
    }
}
