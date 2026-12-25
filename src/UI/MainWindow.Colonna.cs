// YA-PING - Calcolo previsionale con i comandi in una colonna a sinistra e le 24 ore accanto a ogni sciame:
// bozzetto «B, Comandi a sinistra e 24 ore» approvato da IC8TEM il 24/12/2026 («Comandi a sinistra e 24h»).
// A 1024x768 si vede tutto senza scorrere; con finestre piu' basse scorre solo la colonna.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using YAPING;

namespace YAMS
{
    public partial class MainWindow
    {
        // la Vista MSHV conosce la trasmissione e il rotore: chiede conferma, manda la direzione e dice se tenerla scelta
        public static Func<string, Aim, HotSpots, Func<bool>, Action<string>, Task<bool>> Rotor;
        public static Action<string, Aim> AimChosen;

        const double ColWidth = 184;
        Border colBox;                                     // colonna dei comandi (pulsante «Comandi»)
        readonly Grid subBars = new Grid();                // barre delle sottolinguette, sotto quella principale
        TextBox txtHomeCol; NumericUpDown numHomeCol;      // copie della mia stazione, che resta anche in Diretta
        readonly ToggleButton[] aimBtn = new ToggleButton[3];
        HotSpots aimHot; Aim aimSel = Aim.None; string aimKeyY = "", aimHome = "", aimDx = "";
        TextBlock lblPathShort, briefLobe, briefZone, briefHor, briefHigh, briefLow;
        DockPanel calcPage;
        IndexBars bars24;
        ProfileView profile; TableView gridBands; Control geoReport, geoSummary;

        /// <summary>Testo breve; se una lingua non ha ancora la traduzione breve, vale quella del testo intero.</summary>
        static string It(string brief, string full) { return Lang.Code == "it" || Lang.Ha(brief) || !Lang.Ha(full) ? Lang.T(brief) : Lang.T(full); }

        /// <summary>Comando basso (classe «c» di App.axaml), per stare nelle righe della colonna.</summary>
        static T Cx<T>(T c, double width = double.NaN) where T : Control
        {
            c.Classes.Add("c");
            c.Margin = new Thickness(2, 1);
            if (c is TemplatedControl tc) tc.FontSize = 12;
            if (c is NumericUpDown n) { n.ShowButtonSpinner = false; n.TextAlignment = TextAlignment.Right; }
            if (!double.IsNaN(width)) c.Width = width;
            return c;
        }

        /// <summary>Riga di comandi bassa, che va a capo se serve.</summary>
        static Border RowC(params Control[] items)
        {
            foreach (Control c in items) if (!(c is TextBlock) && !(c is Border) && !c.Classes.Contains("c")) { Thickness m = c.Margin; Cx(c); c.Margin = new Thickness(Math.Min(6, m.Left), c.Margin.Top, 2, c.Margin.Bottom); }
            Border b = Row(items); b.Background = Brushes.Transparent; b.Padding = new Thickness(4, 1);
            return b;
        }

        Control ColRow(string label, Control field)
        {
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 23 };
            TextBlock l = new TextBlock { Text = label, FontSize = 12, Foreground = Pal.B(Pal.Muted), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            field.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(field, 1);
            g.Children.Add(l); g.Children.Add(field);
            return g;
        }

        static Control ColLine(params Control[] items)
        {
            StackPanel s = new StackPanel { Orientation = Orientation.Horizontal, Height = 23, Spacing = 4 };
            foreach (Control c in items) { c.VerticalAlignment = VerticalAlignment.Center; s.Children.Add(c); }
            return s;
        }

        static Border ColSep() { return new Border { Height = 1, Background = Pal.B(Pal.Border), Margin = new Thickness(0, 2) }; }

        void BuildCommandColumn()
        {
            StackPanel p = new StackPanel { Margin = new Thickness(8, 2) };
            // la mia stazione: stessa cosa del riquadro in Diretta
            txtHomeCol = Cx(T(txtHome.Text, 78, true), 78);
            numHomeCol = Cx(N(0, 5000, numHomeAlt.Value ?? 0, 0, 10, 60), 58);
            WhenChanged(txtHomeCol, TextBox.TextProperty, () => { if (txtHome.Text != txtHomeCol.Text) txtHome.Text = txtHomeCol.Text; });
            WhenChanged(txtHome, TextBox.TextProperty, () => { if (txtHomeCol.Text != txtHome.Text) txtHomeCol.Text = txtHome.Text; RefreshAims(); });
            WhenChanged(numHomeCol, NumericUpDown.ValueProperty, () => { if (numHomeCol.Value.HasValue && numHomeAlt.Value != numHomeCol.Value) numHomeAlt.Value = numHomeCol.Value; });
            WhenChanged(numHomeAlt, NumericUpDown.ValueProperty, () => { if (numHomeAlt.Value.HasValue && numHomeCol.Value != numHomeAlt.Value) numHomeCol.Value = numHomeAlt.Value; });
            txtHomeCol.KeyDown += (s, e) => { if (e.Key == Key.Enter) Recalc(); };
            p.Children.Add(ColRow(It("Mio locatore", "Il mio locator"), txtHomeCol));
            p.Children.Add(ColRow(It("Mia quota, m", "quota m"), numHomeCol));

            p.Children.Add(ColRow(Lang.T("Corrispondente"), Cx(txtDxCall, 78)));
            p.Children.Add(ColRow(It("Suo locatore", "locator"), Cx(txtDx, 78)));
            p.Children.Add(ColRow(It("Sua quota, m", "quota m"), Cx(numDxAlt, 58)));
            // un locatore diverso da quello del CALL3 diventa voce a mano e si scrive subito dentro data/call3.txt
            btnDxSave = Cx(B(Lang.T("Memorizza"))); btnDxSave.IsEnabled = false;
            ToolTip.SetTip(btnDxSave, Lang.T("Il locator scritto è diverso da quello dell'archivio CALL3: premi per aggiornarlo e memorizzarlo (voce a mano, scritta subito anche dentro call3.txt)."));
            btnDxSave.Click += (s, e) => SaveDxLocator();
            WhenChanged(txtDx, TextBox.TextProperty, () => { UpdateDxSaveButton(); RefreshAims(); });
            WhenChanged(txtDxCall, TextBox.TextProperty, () => { UpdateDxSaveButton(); RefreshAims(); });
            Button calc = Cx(B(Lang.T("Calcola"))); calc.Classes.Add("accent");
            calc.Click += (s, e) => Recalc();
            Grid gb = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = 25 };
            calc.HorizontalAlignment = HorizontalAlignment.Stretch; calc.HorizontalContentAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(calc, 1); gb.Children.Add(btnDxSave); gb.Children.Add(calc);
            p.Children.Add(gb);
            // esito della ricerca nel CALL3: una riga, il testo intero nel fumetto
            lblDxCall3.FontSize = 11; lblDxCall3.Margin = new Thickness(0, 1); lblDxCall3.TextTrimming = TextTrimming.CharacterEllipsis; lblDxCall3.IsVisible = false;
            WhenChanged(lblDxCall3, TextBlock.TextProperty, () => { lblDxCall3.IsVisible = !string.IsNullOrEmpty(lblDxCall3.Text); ToolTip.SetTip(lblDxCall3, lblDxCall3.Text); });
            p.Children.Add(lblDxCall3);

            p.Children.Add(ColSep());
            for (int i = 0; i < 3; i++)
            {
                Aim a = (Aim)i;
                ToggleButton b = new ToggleButton { Content = HotSpots.Name(a), HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = false };
                b.Classes.Add("aim"); Cx(b);
                ToolTip.SetTip(b, Lang.F("{0}. Clic: manda questa direzione al rotore scelto in ☰ > Opzioni > Rotore.", HotSpots.Aiuto(a)));
                b.Click += async (s, e) => await ChooseAim(a);
                aimBtn[i] = b; p.Children.Add(b);
            }

            p.Children.Add(ColSep());
            p.Children.Add(ColRow(It("Quota scie, km", "Quota scie km"), Cx(numLayer, 58)));
            p.Children.Add(ColLine(Cx(chkLayerRadar)));
            p.Children.Add(ColRow(Lang.T("Elevazione lobo °"), Cx(numElev, 58)));
            p.Children.Add(ColRow(It("Boom Yagi, m", "Antenna Yagi: boom m"), Cx(numBoom, 58)));
            lblAnt.FontSize = 11; lblAnt.Margin = new Thickness(0); lblAnt.TextTrimming = TextTrimming.CharacterEllipsis;
            WhenChanged(lblAnt, TextBlock.TextProperty, () => ToolTip.SetTip(lblAnt, lblAnt.Text));
            p.Children.Add(lblAnt);
            chkLobe.FontWeight = FontWeight.Normal;
            p.Children.Add(ColLine(Cx(chkLobe)));
            dtCalc.MinHeight = 0; dtCalc.Padding = new Thickness(4, 1);
            p.Children.Add(ColRow(It("Data", "Data del calcolo (UTC)"), Cx(dtCalc, 116)));
            chkRefr.Content = It("Rifrazione GFS", "Rifrazione troposferica (GFS)");
            p.Children.Add(ColLine(Cx(chkRefr)));
            p.Children.Add(ColRow(It("HOT dal medio, km", "Hot spot dal punto medio km"), Cx(numHotKm, 50)));
            p.Children.Add(ColLine(Cx(chkHotAuto)));
            p.Children.Add(ColLine(Cx(chkHot), Cx(chkMap)));
            p.Children.Add(ColLine(Cx(chkTopView)));

            colBox.Child = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            UpdateDxSaveButton();
            RefreshAims();
        }

        TextBlock Brief(Color c)
        {
            return new TextBlock { FontSize = 11, Foreground = Pal.B(c), TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = false, Margin = new Thickness(0, 2, 0, 0) };
        }

        void BuildCalcPage(DockPanel page)
        {
            calcPage = page;
            BuildCommandColumn();
            DockPanel.SetDock(colBox, Dock.Left);
            page.Children.Add(colBox);

            // sotto, su tutta la larghezza: gli sciami con le 24 ore
            Border tab = new Border { BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 1, 0, 0), Child = lvSky };
            DockPanel.SetDock(tab, Dock.Bottom);
            page.Children.Add(tab);

            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("54*,46*") };
            page.Children.Add(g);

            // mappa: in alto una riga con i dati del momento scelto, in basso a sinistra la legenda
            lblEffStrip.FontSize = 11; lblEffStrip.FontWeight = FontWeight.Normal; lblEffStrip.TextWrapping = TextWrapping.NoWrap; lblEffStrip.TextTrimming = TextTrimming.CharacterEllipsis;
            lblEffStrip.Margin = new Thickness(8, 3, 8, 1);
            WhenChanged(lblEffStrip, TextBlock.TextProperty, () => ToolTip.SetTip(lblEffStrip, lblEffStrip.Text));
            DockPanel mapCol = new DockPanel();
            DockTop(mapCol, lblEffStrip);
            StackPanel leg = new StackPanel { Spacing = 1 };
            LegendItem(leg, SkyPal.Green, Lang.T("tratta / DX"));
            LegendItem(leg, Color.FromRgb(255, 210, 90), Lang.T("scorrimento sciame"));
            LegendItem(leg, Color.FromRgb(255, 240, 200), Lang.T("lobo antenna"));
            Button all = Cx(B(Lang.T("Legenda")));
            StackPanel full = new StackPanel { Width = 240 };
            full.Children.Add(BuildMapLegend()); lblMapCaption.Margin = new Thickness(8, 0, 8, 8); full.Children.Add(lblMapCaption);
            all.Flyout = new Flyout { Content = full, Placement = PlacementMode.TopEdgeAlignedLeft };
            all.HorizontalAlignment = HorizontalAlignment.Left; all.Margin = new Thickness(0, 3, 0, 0);
            leg.Children.Add(all);
            leg.HorizontalAlignment = HorizontalAlignment.Left; leg.VerticalAlignment = VerticalAlignment.Bottom; leg.Margin = new Thickness(8, 0, 0, 6);
            Grid map = new Grid(); map.Children.Add(sky); map.Children.Add(leg);
            mapCol.Children.Add(map);
            g.Children.Add(mapCol);

            // a destra: volta celeste con i numeri della tratta, e la sezione
            lblPathShort = new TextBlock { FontSize = 11, LineHeight = 15, Foreground = Pal.B(Pal.Fore), TextWrapping = TextWrapping.Wrap };
            briefLobe = Brief(Pal.OrangeText); briefZone = Brief(Pal.OrangeText); briefHor = Brief(Pal.OrangeText); briefHigh = Brief(Pal.Yellow); briefLow = Brief(Pal.Azure);
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
            info.Children.Add(lblPathShort);
            foreach (TextBlock t in new[] { briefZone, briefHor, briefLobe, briefHigh, briefLow }) info.Children.Add(t);
            Border infoBox = new Border { Background = Brushes.Transparent, ClipToBounds = true, Child = info };
            lblPathInfo.MaxWidth = 460; ToolTip.SetTip(lblPathShort, lblPathInfo);
            Grid mid = new Grid { ColumnDefinitions = new ColumnDefinitions("50*,50*") };
            Grid.SetColumn(infoBox, 1); mid.Children.Add(skySmall); mid.Children.Add(infoBox);
            Border sec = new Border { BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(0, 1, 0, 0), Child = section };
            Grid right = new Grid { RowDefinitions = new RowDefinitions("52*,48*") };
            Grid.SetRow(sec, 1); right.Children.Add(mid); right.Children.Add(sec);
            Border rb = new Border { BorderBrush = Pal.B(Pal.Border), BorderThickness = new Thickness(1, 0, 0, 0), Child = right };
            Grid.SetColumn(rb, 1); g.Children.Add(rb);

            page.SizeChanged += (s, e) => { lvSky.MaxHeight = Math.Max(90, e.NewSize.Height * 0.34); };
            lvSky.SizeChanged += (s, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) FitSkyTable(); };
        }

        static void LegendItem(StackPanel into, Color c, string text)
        {
            StackPanel r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            r.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Width = 8, Height = 8, Fill = Pal.B(c), Stroke = Tema.Scuro ? null : Pal.B(Pal.A(110, Pal.Fore)), StrokeThickness = 0.7, VerticalAlignment = VerticalAlignment.Center });
            r.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = Pal.B(Pal.Fore) });
            into.Children.Add(r);
        }

        // ------------------------------------------------------------ sciami e 24 ore
        const int SkyCols = 10;
        static readonly double[] SkyWidths = { 104, 34, 32, 32, 38, 30, 28, 64, 42, 42 };

        TableView MakeSkyTable()
        {
            string[] full = { Lang.T("Sciame"), Lang.T("Sigla"), Lang.T("ZHR ora"), Lang.T("Azimut"), Lang.T("Elev."), Lang.T("Effic. %"), Lang.T("Lato"), Lang.T("Punt. migliore"), Lang.T("Sorge"), Lang.T("Tramonta") };
            string[] brief = { full[0], full[1], "ZHR", It("Az.", "Azimut"), full[4], It("Eff.", "Effic. %"), full[6], It("Punt.", "Punt. migliore"), full[8], It("Tram.", "Tramonta") };
            List<string> cols = new List<string>(brief), tips = new List<string>(full);
            List<double> w = new List<double>(SkyWidths);
            List<int> al = new List<int>(new int[SkyCols]);
            for (int h = 0; h < 24; h++) { cols.Add(h.ToString("00")); tips.Add(h.ToString("00") + ":00-" + h.ToString("00") + ":59 UTC"); w.Add(16); al.Add(1); }
            TableView t = MakeTable(cols.ToArray(), w.ToArray());
            t.HeaderTips = tips.ToArray(); t.ColumnAlign = al; t.StretchLastColumn = false;
            t.CellPad = 3; t.RowHeight = 18; t.HeaderHeight = 19; t.HeaderFontSize = 11; t.HeaderLines = false;
            return t;
        }

        // le prime colonne restano fisse, le 24 ore si dividono lo spazio che resta
        void FitSkyTable()
        {
            double w = lvSky.Bounds.Width / Math.Max(0.5, UiScale.Font);
            if (w < 100) return;
            double hw = Math.Max(13, (w - SkyWidths.Sum() - 6) / 24);
            for (int h = 0; h < 24; h++) lvSky.ColumnWidths[SkyCols + h] = hw;
            lvSky.InvalidateVisual();
        }

        // efficienza a meta' di ogni ora: si ricalcola solo se cambiano tratta (modello) o giorno
        PathModel heatModel; DateTime heatDay;
        readonly Dictionary<string, double[]> heatEff = new Dictionary<string, double[]>(), heatLeft = new Dictionary<string, double[]>();

        void HeatFor(Shower s, DateTime day, out double[] eff, out double[] left)
        {
            if (!ReferenceEquals(heatModel, model) || heatDay != day) { heatEff.Clear(); heatLeft.Clear(); heatModel = model; heatDay = day; }
            if (heatEff.TryGetValue(s.Code, out eff) && heatLeft.TryGetValue(s.Code, out left)) return;
            eff = new double[24]; left = new double[24];
            for (int h = 0; h < 24; h++)
            {
                double z, lf; Vec3 v = RadiantVec(s, day.AddHours(h + 0.5), out z);
                eff[h] = model.Efficiency(v, out lf); left[h] = lf;
            }
            heatEff[s.Code] = eff; heatLeft[s.Code] = left;
        }

        TableRow SkyRow(Shower s, DateTime t, RadiantMark m, bool valid, string rise, string set)
        {
            string[] c = new string[SkyCols + 24], tips = new string[SkyCols + 24];
            Color?[] back = new Color?[SkyCols + 24];
            bool up = m.El > 0, eff = up && m.Eff > 1;
            string side = m.LeftFrac >= 0.5 ? "A" : "B";
            c[0] = Lang.T(s.Name); tips[0] = c[0];
            c[1] = s.Code;
            c[2] = m.Zhr >= 10 ? m.Zhr.ToString("F0") : m.Zhr.ToString("F1");
            c[3] = m.Az.ToString("F0") + "°";
            c[4] = m.El.ToString("F0") + "°" + (m.El > HighRadiantDeg ? "↑" : "");
            c[5] = up ? m.Eff.ToString("F0") : "-";
            c[6] = eff ? side : "-";
            if (eff) tips[6] = side + " " + (100 * Math.Max(m.LeftFrac, 1 - m.LeftFrac)).ToString("F0") + "%";
            // miglior puntamento: ortogonale alla direzione di arrivo dello sciame (azimut del radiante +-90°)
            double p1 = Astro.Norm360(m.Az + 90), p2 = Astro.Norm360(m.Az - 90);
            c[7] = up ? Math.Min(p1, p2).ToString("F0") + "/" + Math.Max(p1, p2).ToString("F0") + "°" : "-";
            c[8] = rise; c[9] = set; tips[8] = rise;
            if (valid)
            {
                double[] e, l; HeatFor(s, t.Date, out e, out l);
                for (int h = 0; h < 24; h++)
                {
                    back[SkyCols + h] = Pal.HeatBack(e[h]);
                    tips[SkyCols + h] = s.Code + " " + h.ToString("00") + ":30 UTC: " + e[h].ToString("F0") + " %" + (e[h] >= 1 ? " · " + (l[h] >= 0.5 ? "A" : "B") : "");
                }
            }
            TableRow row = new TableRow { Cells = c, CellTips = tips, CellBack = back, Tag = s.Code, FontSize = 11 };
            if (up && m.Eff >= 50 && m.Zhr >= 2) row.Fore = Pal.Yellow;
            else if (!up || m.Zhr < 1) row.Fore = Tema.Scuro ? Pal.Rgb(128, 136, 156) : Pal.Rgb(110, 110, 110);
            return row;
        }

        // prima gli sciami che servono adesso, poi quelli sopra l'orizzonte, poi gli altri; il migliore ha il fondo verde
        void ShowSkyRows(List<TableRow> rows, DateTime t)
        {
            Dictionary<string, RadiantMark> by = new Dictionary<string, RadiantMark>();
            foreach (RadiantMark m in sky.Marks) by[m.Code] = m;
            Func<TableRow, double> score = r => { RadiantMark m = by[(string)r.Tag]; return m.El > 0 ? m.Zhr * m.Eff / 100.0 : -1; };
            List<TableRow> sorted = rows.OrderByDescending(score).ThenByDescending(r => by[(string)r.Tag].Zhr).ToList();
            if (sorted.Count > 0 && score(sorted[0]) > 0.05) sorted[0].Back = Pal.OkBg;
            lvSky.MarkColumn = SkyCols + t.Hour;
            lvSky.Rows = sorted;
            lvSky.SelectedIndex = -1;
            lvSky.Refresh();
        }

        // ------------------------------------------------------------ numeri della tratta e avvisi brevi
        /// <summary>Avviso breve; vuoto se la lingua non ce l'ha (allora si mostra il testo intero).</summary>
        static string Breve(string it, params object[] valori) { return Lang.Code == "it" || Lang.Ha(it) ? new Frase(it, valori).ToString() : ""; }

        void UpdateBriefs()
        {
            if (lblPathShort == null) return;
            Action<TextBlock, Border, TextBlock, string> show = (b, box, full, it) =>
            {
                b.IsVisible = box != null && box.IsVisible;
                b.Text = "⚠ " + (it.Length > 0 ? it : full.Text);
                ToolTip.SetTip(b, full.Text);
            };
            bool both = model != null && model.HotA != null && model.HotB != null && model.HotA.InLobe && model.HotB.InLobe;
            show(briefLobe, boxLobeWarn, lblLobeWarn, Breve(both ? "HOT A e B già nel lobo: basta la direzione diretta" : "un HOT è già nel lobo dell'antenna"));
            show(briefZone, boxNoZoneSky, lblNoZoneSky, Breve("le due stazioni non vedono una zona comune"));
            show(briefHor, boxHorizon, lblHorizon, Breve("tratta oltre l'orizzonte della scia"));
            show(briefHigh, boxHighRad, lblHighRad, Breve("radiante troppo alto (oltre {0}°)", HighRadiantDeg.ToString("F0")));
            show(briefLow, boxLowAlong, lblLowAlong, Breve("radiante basso lungo la tratta: ascolta"));
            if (model == null || !model.Valid) { lblPathShort.Text = ""; return; }
            List<string> l = new List<string> { Lang.F("Tratta {0}: {1:F0} km, az. {2:F0}°", PathLabel(), model.DistKm, model.BearingHomeToDx) };
            foreach (HotPoint h in new[] { model.HotA, model.HotB })
                if (h != null) l.Add(Lang.T(h.Label) + ": " + h.BearingFromHome.ToString("F0") + "° (" + h.SideScatterDeg.ToString("+0;-0") + "°)");
            if (model.LimitA != null) l.Add(Lang.F("Limiti zona comune: A {0:F0}° ({1:+0;-0}°), B {2:F0}° ({3:+0;-0}°)", model.LimitA.BearingFromHome, model.LimitA.SideScatterDeg, model.LimitB.BearingFromHome, model.LimitB.SideScatterDeg));
            if (!string.IsNullOrEmpty(recommendShort)) l.Add(recommendShort);
            lblPathShort.Text = string.Join("\n", l);
        }

        // ------------------------------------------------------------ Diretta, HOT A, HOT B
        // i gradi valgono solo per i due locatori dell'ultimo calcolo: se uno cambia, i pulsanti si spengono fino a «Calcola»
        void SetAimModel()
        {
            aimHot = HotSpots.From(model); aimHome = Up(txtHome); aimDx = Up(txtDx);
            RefreshAims();
        }

        void RefreshAims()
        {
            if (aimBtn[2] == null) return;
            string key = HotSpots.Key(txtDxCall.Text, txtDx.Text);
            bool fresh = aimHot != null && Up(txtHome) == aimHome && Up(txtDx) == aimDx;
            if (key != aimKeyY || !fresh || aimSel != Aim.None && !aimHot.Has(aimSel)) aimSel = Aim.None;
            aimKeyY = key;
            for (int i = 0; i < 3; i++)
            {
                Aim a = (Aim)i; bool ok = fresh && aimHot.Has(a);
                aimBtn[i].Content = HotSpots.Name(a) + (ok ? " " + aimHot.Az(a) + "°" : "");
                aimBtn[i].IsEnabled = ok; aimBtn[i].IsChecked = ok && aimSel == a;
            }
        }

        async Task ChooseAim(Aim a)
        {
            HotSpots h = aimHot;
            if (h == null || !h.Has(a) || Rotor == null) { RefreshAims(); return; }
            string key = aimKeyY; int az = h.Az(a);
            bool keep = await Rotor((txtDxCall.Text ?? "").Trim(), a, h, () => key == aimKeyY && aimBtn[(int)a].IsEnabled && aimHot != null && aimHot.Az(a) == az, s => status.Text = s);
            if (keep && key == aimKeyY) { aimSel = a; AimChosen?.Invoke(key, a); }
            RefreshAims();
        }

        /// <summary>Direzione scelta nella Vista MSHV per lo stesso corrispondente.</summary>
        public void SetAim(string key, Aim a) { if (key == aimKeyY) { aimSel = a; RefreshAims(); } }

        /// <summary>Banda scelta nella fascia di YA-PING (40 MHz qui non c'è: resta quella di prima).</summary>
        public void SetBand(int mhz)
        {
            int i = Array.IndexOf(cmbBand.ItemsSource as string[] ?? new string[0], mhz.ToString(CultureInfo.InvariantCulture));
            if (i >= 0 && cmbBand.SelectedIndex != i) cmbBand.SelectedIndex = i;
        }

        // ------------------------------------------------------------ Geometria: profilo e bande in vista, resoconto intero a richiesta
        Control BuildGeoBody(Control report)
        {
            geoReport = report; geoReport.IsVisible = false;
            profile = new ProfileView { Margin = new Thickness(8) };
            gridBands = MakeTable(new[] { Lang.T("Banda MHz"), Lang.T("Attenuazione"), Lang.T("Scie, su 144 MHz"), Lang.T("Durata, su 144 MHz") }, new double[] { 80, 100, 110, 110 });
            gridBands.Selectable = false; gridBands.RowHeight = 24; gridBands.HeaderLines = false;
            DockPanel right = new DockPanel();
            DockTop(right, gridBands);
            right.Children.Add(chartElev);
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("55*,45*") };
            Grid.SetColumn(right, 1); g.Children.Add(profile); g.Children.Add(right);
            geoSummary = g;
            Grid host = new Grid(); host.Children.Add(geoSummary); host.Children.Add(geoReport);
            return host;
        }

        ToggleButton ReportToggle()
        {
            ToggleButton b = new ToggleButton { Content = Lang.T("Resoconto completo") };
            b.Classes.Add("aim");
            b.IsCheckedChanged += (s, e) => { geoReport.IsVisible = b.IsChecked == true; geoSummary.IsVisible = b.IsChecked != true; };
            return b;
        }

        void UpdateGeoSummary(double q)
        {
            if (profile == null) return;
            profile.Model = model; profile.HomeName = Up(txtHome); profile.DxName = Up(txtDx); profile.InvalidateVisual();
            List<TableRow> rows = new List<TableRow>();
            foreach (double fb in new double[] { 28, 50, 70, 144, 222, 432 })
            {
                double loss = MsGeometry.PathLossDb(model.Home, model.HomeAltKm, model.Dx, model.DxAltKm, model.Mid, model.LayerKm, fb, q, 90, true);
                TableRow r = new TableRow { Cells = new[] { fb.ToString("F0"), loss.ToString("F1") + " dB", "x " + MsGeometry.CountScale(144, fb, 3).ToString("G3"), "x " + MsGeometry.DurationScale(144, fb).ToString("G3") } };
                if (Math.Abs(fb - BandMHz) < 1) r.Back = Pal.OkBg;
                rows.Add(r);
            }
            gridBands.Rows = rows; gridBands.Refresh();
        }

        // ------------------------------------------------------------ ora migliore e sciame migliore: breve nella finestra bassa
        string bestFull = "", bestShort = "", showerFull = "", showerShort = "";
        void ShowBest()
        {
            if (glBest == null) return;
            glBest.Text = compact ? bestShort : bestFull;
            glShower.Text = compact ? showerShort : showerFull;
        }
    }
}
