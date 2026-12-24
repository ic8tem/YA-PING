// YA-PING - disegni delle pagine previsionali (bozzetto «Comandi a sinistra e 24 ore», approvato da IC8TEM il 24/12/2026).
// Licenza GNU GPL v3 o successiva.
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace YAMS
{
    /// <summary>Indice della tratta nelle 24 ore UTC: colonne arancioni con il lato A prevalente, viola con il lato B.</summary>
    public class IndexBars : Control
    {
        public static readonly Color SideA = Color.FromRgb(245, 158, 11), SideB = Color.FromRgb(192, 132, 252);
        double[] idx = new double[24], wa = new double[24], wb = new double[24];
        int mark = -1;

        public IndexBars() { ClipToBounds = true; }

        public void Set(double[] index, double[] a, double[] b, int markHour) { idx = index; wa = a; wb = b; mark = markHour; InvalidateVisual(); }

        internal static FormattedText Ft(string s, double size, Color c, FontWeight w = FontWeight.Normal)
        {
            return new FormattedText(s ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, w), size * UiScale.Font, new ImmutableSolidColorBrush(c));
        }

        public override void Render(DrawingContext ctx)
        {
            double W = Bounds.Width, H = Bounds.Height;
            ctx.DrawRectangle(Pal.B(Pal.Back), null, new Rect(0, 0, W, H));
            double left = 40 * UiScale.Font, bottom = 20 * UiScale.Font, top = 8;
            if (W < 200 || H < 60) return;
            double max = 0; foreach (double v in idx) max = Math.Max(max, v);
            if (max <= 0) max = 1;
            max *= 1.08;
            double ph = H - top - bottom, cw = (W - left - 8) / 24;
            int lines = ph > 140 ? 4 : 2;
            for (int i = 0; i <= lines; i++)
            {
                double y = Math.Round(top + ph * (1 - i / (double)lines)) + 0.5;
                ctx.DrawLine(Pal.P(Pal.ChartGrid, 1), new Point(left, y), new Point(W - 8, y));
                FormattedText t = Ft((max * i / lines).ToString("F1", CultureInfo.CurrentCulture), 11, Pal.Muted);
                ctx.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
            }
            for (int h = 0; h < 24; h++)
            {
                double bh = ph * idx[h] / max, x = left + h * cw;
                if (bh > 0.5)
                    ctx.DrawRectangle(Pal.B(wa[h] >= wb[h] ? SideA : SideB), h == mark ? Pal.P(Pal.Fore, 1) : null, new Rect(x + 3, top + ph - bh, Math.Max(2, cw - 6), bh), 2, 2);
                FormattedText t = Ft(h.ToString("00"), 11, h == mark ? Pal.Fore : Pal.Muted, h == mark ? FontWeight.Bold : FontWeight.Normal);
                ctx.DrawText(t, new Point(x + (cw - t.Width) / 2, H - bottom + 2));
            }
        }
    }

    /// <summary>Profilo della tratta: terreno curvo, strato delle scie e percorso dalle due stazioni al punto medio (altezze ingrandite).</summary>
    public class ProfileView : Control
    {
        public PathModel Model;
        public string HomeName = "", DxName = "";

        public ProfileView() { ClipToBounds = true; }

        public override void Render(DrawingContext ctx)
        {
            double W = Bounds.Width, H = Bounds.Height;
            Rect all = new Rect(0, 0, W, H);
            ctx.DrawRectangle(Pal.B(Color.FromRgb(13, 26, 74)), null, all);
            if (Model == null || !Model.Valid || W < 160 || H < 100) return;
            double d = Model.DistKm, layer = Model.LayerKm, sag = d * d / (8 * 6371.0);
            double x0 = 24, x1 = W - 24, foot = 24 * UiScale.Font;
            // altezze ingrandite al massimo 2,6 volte le distanze, come nel bozzetto approvato, e disegno a mezza altezza
            double k = Math.Min((H - foot - 90) / (sag + layer), 2.6 * (x1 - x0) / d);
            double y0 = (H - foot + k * (sag + layer)) / 2;
            Func<double, double> X = s => x0 + (x1 - x0) * s / d;
            Func<double, double, double> Y = (s, alt) => y0 - k * (s * (d - s) / (2 * 6371.0) + alt);
            Action<double, IPen> curve = (alt, pen) =>
            {
                Point p = new Point(X(0), Y(0, alt));
                for (int i = 1; i <= 60; i++) { double s = d * i / 60; Point q = new Point(X(s), Y(s, alt)); ctx.DrawLine(pen, p, q); p = q; }
            };
            curve(0, Pal.P(Color.FromRgb(201, 160, 106), 2));
            curve(layer, Pal.P(Color.FromRgb(125, 211, 252), 1, Pal.Dash));
            Label(ctx, Lang.T("quota delle scie"), Color.FromRgb(125, 211, 252), X(d * 0.02), Y(d * 0.2, layer) - 18, 0);
            Label(ctx, Lang.T("terreno"), Color.FromRgb(224, 189, 140), X(d / 2), Y(d / 2, 0) + 4, 1);
            IPen way = Pal.P(Color.FromRgb(134, 239, 172), 2);
            Point a = new Point(X(0), Y(0, Model.HomeAltKm)), b = new Point(X(d), Y(d, Model.DxAltKm)), m = new Point(X(d / 2), Y(d / 2, layer));
            ctx.DrawLine(way, a, m); ctx.DrawLine(way, m, b);
            ctx.DrawEllipse(Pal.B(Color.FromRgb(255, 210, 31)), null, m, 5, 5);
            Label(ctx, HomeName, Color.FromRgb(255, 154, 168), a.X - 8, y0 + 10, 0);
            Label(ctx, DxName, Color.FromRgb(134, 239, 172), b.X + 8, y0 + 10, 2);
            Label(ctx, Lang.T("Punto medio (forward)") + " · " + layer.ToString("F0") + " km", Color.FromRgb(255, 229, 138), m.X, m.Y - 28, 1);
            string low = Lang.F("Elevazione verso il punto medio {0:F1}°", Model.ElevToMidDeg);
            if (Model.LimitA != null && Model.LimitB != null) low += " · " + Lang.F("zona comune da {0:F0}° a {1:F0}°", Model.LimitA.BearingFromHome, Model.LimitB.BearingFromHome);
            Label(ctx, low, Color.FromRgb(200, 208, 226), 8, H - foot, 0);
        }

        static void Label(DrawingContext ctx, string s, Color c, double x, double y, int align)
        {
            FormattedText t = IndexBars.Ft(s, 11, c, FontWeight.SemiBold);
            double l = align == 0 ? x : align == 1 ? x - t.Width / 2 : x - t.Width;
            ctx.DrawText(t, new Point(l, y));
        }
    }
}
