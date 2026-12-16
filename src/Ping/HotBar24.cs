// YA-PING - fascia delle 24 ore (bozzetto A): sopra le barre dell'HOT di un lato, sotto quelle dell'altro, la riga «ora»
// e il prossimo sked. Valori dalla previsione di YA-MS (somma di ZHR x efficienza degli sciami attivi, per lato).
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace YAPING
{
    public sealed class HotBar24 : Control
    {
        public PathForecast Forecast;
        public DateTime? Sked; public string SkedText = "";
        public string Hint = "";
        // bozzetto RX/TX: ping decodificati del corrispondente (puntini sul lato A o B) e periodi trasmessi (tacche rosse)
        public readonly List<(DateTime t, bool a)> Pings = new List<(DateTime, bool)>();
        public readonly List<DateTime> TxPeriods = new List<DateTime>();
        public bool TxNow;

        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            dc.FillRectangle(PingTheme.B(PingTheme.Back), new Rect(0, 0, w, h));
            var tf = new Typeface(PingTheme.Font);
            var f = Forecast;
            string nameA = f != null && f.Valid ? "HOT " + f.HotAName : "HOT A", nameB = f != null && f.Valid ? "HOT " + f.HotBName : "HOT B";
            double left = 100, right = w - 8, mid = Math.Round(h / 2) + 2, half = h / 2 - 20;
            Txt(dc, tf, nameA, 12, PingTheme.West, 10, mid - half / 2 - 8);
            Txt(dc, tf, nameB, 12, PingTheme.East, 10, mid + half / 2 - 2);
            if (f == null || !f.Valid)
            {
                Txt(dc, tf, f == null ? "Scrivi il tuo locatore e quello del DX per la previsione della tratta" : f.Message, 12, PingTheme.Muted, left, 6);
                return;
            }
            double max = 1e-9;
            for (int i = 0; i < 24; i++) max = Math.Max(max, Math.Max(f.HourA[i], f.HourB[i]));
            double bw = (right - left) / 24.0;
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < 24; i++)
            {
                double x = left + i * bw;
                DateTime hr = f.From.AddHours(i);
                bool past = hr.AddHours(1) <= now;
                double ha = Math.Max(1, f.HourA[i] / max * (half - 6)), hb = Math.Max(1, f.HourB[i] / max * (half - 6));
                byte alpha = past ? (byte)110 : (byte)255;
                bool aBetter = f.HourA[i] >= f.HourB[i];
                var ca = Color.FromArgb(aBetter ? alpha : (byte)(alpha * 0.45), PingTheme.West.R, PingTheme.West.G, PingTheme.West.B);
                var cb = Color.FromArgb(!aBetter ? alpha : (byte)(alpha * 0.45), PingTheme.East.R, PingTheme.East.G, PingTheme.East.B);
                // barre a quarti d'ora come nel bozzetto: quattro barrette per ora
                for (int q = 0; q < 4; q++)
                {
                    double xq = x + q * bw / 4 + 1, wq = Math.Max(1, bw / 4 - 2);
                    dc.FillRectangle(PingTheme.B(ca), new Rect(xq, mid - 9 - ha, wq, ha));
                    dc.FillRectangle(PingTheme.B(cb), new Rect(xq, mid + 9, wq, hb));
                }
                Txt(dc, tf, hr.ToString("HH"), 11, PingTheme.Fore, x + 2, mid - 8);
            }
            double xn = left + (now - f.From).TotalHours * bw;
            dc.DrawLine(new Pen(PingTheme.B(PingTheme.Fore), 2), new Point(xn, 4), new Point(xn, h - 2));
            Txt(dc, tf, "ora", 11, PingTheme.Fore, xn + 4, 2);
            // puntini dei ping e tacche dei periodi TX, solo nella finestra delle 24 ore
            var ok = PingTheme.B(PingTheme.Ok); var red = PingTheme.B(PingTheme.Red);
            int k = 0;
            foreach (var p in Pings)
            {
                double xp = left + (p.t - f.From).TotalHours * bw;
                if (xp < left || xp > right) continue;
                double yp = p.a ? mid - 16 - (k % 3) * 5 : mid + 16 + (k % 3) * 5; k++;
                dc.DrawEllipse(ok, null, new Point(xp, yp), 3, 3);
            }
            foreach (var tp in TxPeriods)
            {
                double xt = left + (tp - f.From).TotalHours * bw;
                if (xt < left || xt > right) continue;
                dc.FillRectangle(red, new Rect(xt, h - 12, 2, 8));
            }
            if (TxNow && TxPeriods.Count > 0) Txt(dc, tf, "▮ periodi trasmessi in quest'ora", 11, PingTheme.Red, xn + 8, h - 16);
            else if (Pings.Count > 0) Txt(dc, tf, "● ping del corrispondente decodificati, sul lato A o B", 11, PingTheme.Muted, xn + 8, h - 16);
            if (Sked.HasValue)
            {
                double xs = left + (Sked.Value - f.From).TotalHours * bw;
                if (xs > left && xs < right)
                {
                    dc.DrawLine(new Pen(PingTheme.B(PingTheme.Ok), 2), new Point(xs, 4), new Point(xs, h - 2));
                    Txt(dc, tf, SkedText, 11, PingTheme.Ok, xs + 4, 2);
                }
            }
            if (!string.IsNullOrEmpty(Hint))
            {
                var ft = new FormattedText(Hint, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 11, PingTheme.B(PingTheme.Muted));
                dc.DrawText(ft, new Point(right - ft.Width - 4, 2));
            }
        }

        static void Txt(DrawingContext dc, Typeface tf, string s, double size, Color c, double x, double y)
        {
            var ft = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, size, PingTheme.B(c));
            dc.DrawText(ft, new Point(x, y));
        }
    }
}
