// YA-PING - pannello del display meteor scatter come MSHV e la Vista MSHV di NBMODES (1.10.0, voce 335):
// cascata in alto (75% dell'altezza), curva di potenza bianca su nero in basso (25%), linee rosse «Dec n» sulle
// decodifiche. Clic sinistro: decodifica del ping con la finestra stretta; clic destro: finestra doppia.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace YAPING
{
    public sealed class MsPanel : Control
    {
        public int PeriodSec = 15;
        public double FLow = 200, FHigh = 2700;      // «Inizio» e «Banda» della riga sotto il display
        public double Tone = 0;                       // Tono: sposta il fondo (dB, -10..+10)
        public double Contrast = 22;                  // Contrasto: dB fra il fondo e il colore pieno (8..40)
        public double WhiteDb = 0;                    // «Livello riga bianca»: alza o abbassa la curva (dB)
        public DateTime Start = DateTime.MinValue;    // inizio del periodo mostrato
        public short[] Samples;                       // campioni a 12000 Hz del periodo (per il clic e per «Salva»)
        public event Action<MsPanel, double, bool> Pick;   // secondi dal periodo, finestra doppia

        const int W = 1200, H = 120;
        WriteableBitmap bmp;
        readonly uint[] pixels = new uint[W * H];
        readonly List<SpecColumn> cols = new List<SpecColumn>();
        readonly List<(double t, int n)> marks = new List<(double, int)>();
        double floorDb = double.NaN;
        bool fixedFloor;
        double hoverT = -1;

        public const string Aiuto = "Clic sinistro su un ping: lo decodifica con la finestra stretta; clic destro: finestra doppia";

        public MsPanel()
        {
            ClipToBounds = true;
            Cursor = new Cursor(StandardCursorType.Cross);
        }

        public IReadOnlyList<SpecColumn> Columns => cols;

        public void Clear()
        {
            cols.Clear(); marks.Clear(); floorDb = double.NaN; fixedFloor = false; Samples = null;
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Col(0);
            Upload(); InvalidateVisual();
        }

        /// <summary>Il pannello del periodo precedente prende tutto da quello corrente.</summary>
        public void CopyFrom(MsPanel o)
        {
            cols.Clear(); cols.AddRange(o.cols);
            marks.Clear(); marks.AddRange(o.marks);
            floorDb = o.floorDb; fixedFloor = o.fixedFloor; Start = o.Start; Samples = o.Samples; PeriodSec = o.PeriodSec;
            Array.Copy(o.pixels, pixels, pixels.Length);
            Upload(); InvalidateVisual();
        }

        /// <summary>Fondo fisso (periodo intero gia' noto, WAV): mediana delle mediane delle colonne.</summary>
        public void SetFloor(List<SpecColumn> c)
        {
            var m = new List<double>();
            foreach (var x in c) { var s = (float[])x.Db.Clone(); Array.Sort(s); m.Add(s[s.Length / 2]); }
            if (m.Count == 0) return;
            m.Sort(); floorDb = m[m.Count / 2]; fixedFloor = true;
        }

        public void AddMark(double t, int n) { marks.Add((t, n)); InvalidateVisual(); }
        public IReadOnlyList<(double t, int n)> Marks => marks;

        public void AddColumn(SpecColumn c)
        {
            cols.Add(c);
            var s = (float[])c.Db.Clone(); Array.Sort(s);
            double med = s[s.Length / 2];
            // il fondo segue in fretta verso l'alto quando e' molto sotto (inizio, silenzio), lentamente altrimenti
            if (!fixedFloor) floorDb = double.IsNaN(floorDb) || med < -50 && floorDb < -50 ? med : floorDb + (med > floorDb + 6 ? 0.3 : 0.05) * (med - floorDb);
            Paint(c, floorDb);
        }

        /// <summary>Ridisegna la cascata (cambio di tono, contrasto, inizio o banda).</summary>
        public void Repaint()
        {
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Col(0);
            double fl = floorDb;
            foreach (var c in cols) Paint(c, double.IsNaN(fl) ? 0 : fl);
            Flush();
        }

        void Paint(SpecColumn c, double floor)
        {
            int x0 = (int)Math.Floor((c.T - (double)RxEngine.Hop / RxEngine.Fs) / PeriodSec * W), x1 = (int)Math.Ceiling(c.T / PeriodSec * W);
            x0 = Math.Max(0, x0); x1 = Math.Min(W, Math.Max(x0 + 1, x1));
            if (x0 >= W) return;
            double binHz = (double)RxEngine.Fs / RxEngine.Nfft;
            for (int y = 0; y < H; y++)
            {
                double f = FHigh - (FHigh - FLow) * (y + 0.5) / H;
                int k = Math.Min(c.Db.Length - 1, Math.Max(0, (int)(f / binHz)));
                double v = (c.Db[k] - floor - 2 - Tone) / Math.Max(4, Contrast);
                uint px = Col(v);
                for (int x = x0; x < x1; x++) pixels[y * W + x] = px;
            }
        }

        public void Flush() { Upload(); InvalidateVisual(); }

        // tavolozza della cascata di MSHV: blu, poi azzurro, verde, giallo, rosso per i ping forti
        static uint Col(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            double[][] st = { new[] { 0.0, 24, 52, 180 }, new[] { 0.35, 34, 70, 205 }, new[] { 0.55, 60, 150, 240 }, new[] { 0.72, 70, 220, 150 }, new[] { 0.88, 255, 225, 40 }, new[] { 1.0, 255, 80, 30 } };
            int i = 1; while (i < st.Length - 1 && v > st[i][0]) i++;
            double t = (v - st[i - 1][0]) / (st[i][0] - st[i - 1][0]);
            byte r = (byte)(st[i - 1][1] + t * (st[i][1] - st[i - 1][1])), g = (byte)(st[i - 1][2] + t * (st[i][2] - st[i - 1][2])), b = (byte)(st[i - 1][3] + t * (st[i][3] - st[i - 1][3]));
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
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

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (Bounds.Width < 10) return;
            var pt = e.GetCurrentPoint(this);
            double t = pt.Position.X / Bounds.Width * PeriodSec;
            Pick?.Invoke(this, t, pt.Properties.IsRightButtonPressed);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); hoverT = e.GetPosition(this).X / Math.Max(1, Bounds.Width) * PeriodSec; InvalidateVisual(); }
        protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); hoverT = -1; InvalidateVisual(); }

        static readonly IBrush Black = new ImmutableSolidColorBrush(Colors.Black);
        static readonly IBrush Fill = new ImmutableSolidColorBrush(Color.FromArgb(150, 24, 40, 120));
        static readonly IPen WhitePen = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White), 1);
        static readonly IPen RedPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(255, 74, 60)), 1, new ImmutableDashStyle(new double[] { 3, 3 }, 0));
        static readonly IPen HoverPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 1);

        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w < 10 || h < 20) return;
            double wfH = Math.Round(h * 0.75), cvH = h - wfH;
            if (bmp == null) Clear();
            dc.DrawImage(bmp, new Rect(0, 0, W, H), new Rect(0, 0, w, wfH));
            dc.FillRectangle(Black, new Rect(0, wfH, w, cvH));
            // curva di potenza: 0 dB in fondo, 16 dB in cima alla fascia nera
            if (cols.Count > 1)
            {
                var g = new StreamGeometry();
                var fill = new StreamGeometry();
                using (var c = g.Open())
                using (var f = fill.Open())
                {
                    bool first = true;
                    foreach (var p in cols)
                    {
                        double x = p.T / PeriodSec * w;
                        double y = h - 2 - Math.Max(0, Math.Min(cvH - 3, (p.PowerDb + 1 + WhiteDb) * (cvH - 3) / 16.0));
                        if (first) { c.BeginFigure(new Point(x, y), false); f.BeginFigure(new Point(x, h), true); f.LineTo(new Point(x, y)); first = false; }
                        else { c.LineTo(new Point(x, y)); f.LineTo(new Point(x, y)); }
                    }
                    f.LineTo(new Point(cols[cols.Count - 1].T / PeriodSec * w, h)); f.EndFigure(true);
                }
                dc.DrawGeometry(Fill, null, fill);
                dc.DrawGeometry(null, WhitePen, g);
            }
            var tf = new Typeface("Inter, Segoe UI, DejaVu Sans, sans-serif", FontStyle.Normal, FontWeight.SemiBold);
            foreach (var m in marks)
            {
                double x = Math.Round(m.t / PeriodSec * w) + 0.5;
                dc.DrawLine(RedPen, new Point(x, 0), new Point(x, h));
                var ft = new FormattedText("Dec " + m.n, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 10, Brushes.White);
                dc.DrawText(ft, new Point(Math.Min(w - ft.Width - 2, x + 3), 1));
            }
            if (hoverT >= 0)
            {
                double x = hoverT / PeriodSec * w;
                dc.DrawLine(HoverPen, new Point(x, 0), new Point(x, wfH));
            }
        }
    }
}
