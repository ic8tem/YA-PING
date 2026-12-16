// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - finestra dello stile di previsione: prudente, aggressiva o mista, con il controllo di coerenza per gruppi.
// Le opzioni sono raggruppate per fenomeno fisico. Un misto e' coerente quando dentro ogni gruppo le scelte vanno nella
// stessa direzione (per esempio radiante basso aggressivo e durata prudente, ragionando sulla tratta); e' poco congruente
// quando nello stesso gruppo ci sono scelte opposte sullo stesso fenomeno. Si puo' applicare lo stesso, ma il resoconto
// del calcolo lo segnala. La soglia con l'indice di massa e' in prova: si sceglie qui ma resta fuori dal controllo.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace YAMS
{
    public partial class MainWindow
    {
        // esponente k dagli indici di popolazione degli sciami attivi (stile aggressivo) invece di 3
        bool kFromR;
        TextBlock lblCoherence;

        // un'opzione della finestra: legge e scrive la scelta "aggressiva" sulle caselle della finestra principale
        class StyleOption
        {
            public string Label;
            public bool InCheck = true;   // false: fuori dal controllo di coerenza (opzione in prova)
            public Func<bool> Get;
            public Action<bool> Set;
            public bool Value;            // scelta nella finestra (true = aggressiva)
        }

        class StyleGroup
        {
            public string Title, Why;
            public List<StyleOption> Options = new List<StyleOption>();
            public bool Coherent
            {
                get
                {
                    int a = 0, n = 0;
                    foreach (StyleOption o in Options) if (o.InCheck) { n++; if (o.Value) a++; }
                    return a == 0 || a == n;
                }
            }
        }

        List<StyleGroup> StyleGroups()
        {
            List<StyleGroup> g = new List<StyleGroup>();
            StyleGroup g1 = new StyleGroup { Title = Lang.T("Radiante basso"), Why = Lang.T("Le tre scelte descrivono la stessa situazione: radiante vicino all'orizzonte e punti di riflessione lontani dal punto medio.") };
            g1.Options.Add(new StyleOption { Label = Lang.T("Scie più lunghe con il radiante basso (DJ5HG)"), Get = () => chkTrailLen.IsChecked == true, Set = v => chkTrailLen.IsChecked = v });
            g1.Options.Add(new StyleOption { Label = Lang.T("Radiante fino a −20° sotto l'orizzonte del punto medio"), Get = () => chkBelow.IsChecked == true, Set = v => chkBelow.IsChecked = v });
            g1.Options.Add(new StyleOption { Label = Lang.T("Rifrazione troposferica (GFS)"), Get = () => chkRefr != null && chkRefr.IsChecked == true, Set = v => { if (chkRefr != null) chkRefr.IsChecked = v; } });
            g.Add(g1);
            StyleGroup g2 = new StyleGroup { Title = Lang.T("Indice di popolazione r"), Why = "" };
            g2.Options.Add(new StyleOption { Label = Lang.T("Esponente k: 3 (SM6FHZ) o dagli indici r degli sciami attivi"), Get = () => kFromR, Set = SetKFromR });
            g2.Options.Add(new StyleOption { Label = Lang.T("Soglia di decodifica con l'indice di massa (in prova, fuori dal controllo)"), InCheck = false, Get = () => chkMass.IsChecked == true, Set = v => chkMass.IsChecked = v });
            g.Add(g2);
            StyleGroup g3 = new StyleGroup { Title = Lang.T("Durata dei ping"), Why = Lang.T("La durata osservata e il premio ai punti radenti descrivono lo stesso effetto: scegli una sola logica.") };
            g3.Options.Add(new StyleOption { Label = Lang.T("Durata: teorica λ² o misure HamSCI MSQP"), Get = () => cmbDur != null && cmbDur.SelectedIndex == 1, Set = v => { if (cmbDur != null) cmbDur.SelectedIndex = v ? 1 : 0; } });
            g3.Options.Add(new StyleOption { Label = Lang.T("Ping più lunghi nei punti radenti (sec²φ)"), Get = () => chkGrazing.IsChecked == true, Set = v => chkGrazing.IsChecked = v });
            g.Add(g3);
            StyleGroup g4 = new StyleGroup { Title = Lang.T("Raggio iniziale della scia"), Why = "" };
            g4.Options.Add(new StyleOption { Label = Lang.T("Raggio iniziale: doppio dell'ITU (Stober 2021) o ITU-R P.843"), Get = () => cmbR0 != null && cmbR0.SelectedIndex == 1, Set = v => { if (cmbR0 != null) cmbR0.SelectedIndex = v ? 1 : 0; } });
            g.Add(g4);
            foreach (StyleGroup sg in g) foreach (StyleOption o in sg.Options) o.Value = o.Get();
            return g;
        }

        void SetKFromR(bool v)
        {
            kFromR = v;
            cfg.Set("k_da_r", v);
            double k = 3, r;
            if (v && PopIndexMean(DateTime.UtcNow, out k, out r)) k = Math.Max(1, Math.Min(4, Math.Round(k, 2)));
            else k = 3;
            if (numPrevK != null) numPrevK.Value = Dm(k);
            if (numExp != null) numExp.Value = Dm(Math.Round(k, 1));
        }

        // numero di gruppi con scelte opposte nelle impostazioni attuali (0 = coerente)
        int IncoherentGroups()
        {
            if (chkGrazing == null || chkTrailLen == null) return 0;
            int n = 0;
            foreach (StyleGroup g in StyleGroups()) if (!g.Coherent) n++;
            return n;
        }

        void UpdateCoherenceLabel()
        {
            if (lblCoherence == null) return;
            bool mixed = rbProfPers != null && rbProfPers.IsChecked == true;
            int bad = IncoherentGroups();
            lblCoherence.IsVisible = mixed;
            lblCoherence.Text = bad == 0 ? "✓ " + Lang.T("coerente") : "⚠ " + Lang.T("poco congruente");
            lblCoherence.Foreground = Pal.B(bad == 0 ? Pal.Green : Pal.OrangeText);
        }

        async Task OpenStyleWindow()
        {
            List<StyleGroup> groups = StyleGroups();
            Window w = new Window
            {
                Title = Lang.T("Stile di previsione"),
                Width = 640 * Math.Min(2.0, UiScale.Font),
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Pal.B(Pal.Panel),
                Foreground = Pal.B(Pal.Fore)
            };
            StackPanel root = new StackPanel { Spacing = 8 };
            // i tre stili in alto
            List<Border> cards = new List<Border>();
            Grid cardRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
            TextBlock total = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
            Border totalBox = new Border { Padding = new Thickness(10, 6), CornerRadius = new CornerRadius(4), Child = total };
            StackPanel groupPanel = new StackPanel { Spacing = 6 };
            Action redraw = null;
            Action<bool> setAll = a => { foreach (StyleGroup g in groups) foreach (StyleOption o in g.Options) if (o.InCheck) o.Value = a; redraw(); };
            string[] cardTitle = { Lang.T("Prudente"), Lang.T("Misto…").TrimEnd('…', '.'), Lang.T("Aggressiva") };
            string[] cardSub = { Lang.T("Ogni scelta tiene bassa l'attesa"), Lang.T("Scegli tu, per gruppi"), Lang.T("Ogni scelta va verso il caso favorevole") };
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                StackPanel cp = new StackPanel();
                cp.Children.Add(new TextBlock { Text = cardTitle[i], FontWeight = FontWeight.Bold, FontSize = 14 });
                cp.Children.Add(new TextBlock { Text = cardSub[i], FontSize = 12, Foreground = Pal.B(Pal.Muted), TextWrapping = TextWrapping.Wrap });
                Border b = new Border { Child = cp, Padding = new Thickness(8, 6), Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 2 ? 0 : 4, 0), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Pal.B(Pal.Border), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
                if (k != 1) b.PointerPressed += (s, e) => setAll(k == 2);
                Grid.SetColumn(b, i);
                cardRow.Children.Add(b);
                cards.Add(b);
            }
            root.Children.Add(new TextBlock { Text = Lang.T("Stile di previsione"), FontWeight = FontWeight.Bold, FontSize = 15, Foreground = Pal.B(Pal.Azure) });
            root.Children.Add(cardRow);
            // aiuto alla scelta: situazioni reali che decidono un gruppo intero
            root.Children.Add(new TextBlock { Text = Lang.T("Perché vuoi un misto?"), FontSize = 13, Foreground = Pal.B(Pal.Muted), Margin = new Thickness(0, 4, 0, 0) });
            WrapPanel hints = new WrapPanel();
            Action<string, int, bool> hint = (txt, gi, a) =>
            {
                Button hb = new Button { Content = txt, Margin = new Thickness(0, 0, 6, 4) };
                hb.Classes.Add("pill");
                hb.Click += (s, e) => { foreach (StyleOption o in groups[gi].Options) if (o.InCheck) o.Value = a; redraw(); };
                hints.Children.Add(hb);
            };
            hint(Lang.T("Tratta lunga, vicino al limite"), 0, true);
            hint(Lang.T("Ho conteggi RMOB della mia stazione"), 1, true);
            hint(Lang.T("Lavoro a 432 MHz"), 3, false);
            root.Children.Add(hints);
            root.Children.Add(groupPanel);
            root.Children.Add(totalBox);
            redraw = () =>
            {
                groupPanel.Children.Clear();
                int bad = 0, nA = 0, nP = 0;
                foreach (StyleGroup g in groups)
                {
                    bool coh = g.Coherent;
                    if (!coh) bad++;
                    StackPanel gp = new StackPanel { Spacing = 2 };
                    DockPanel gh = new DockPanel();
                    TextBlock st = new TextBlock { Text = coh ? "✓ " + Lang.T("coerente") : "⚠ " + Lang.T("poco congruente"), FontSize = 12, Foreground = Pal.B(coh ? Pal.Green : Pal.OrangeText) };
                    DockPanel.SetDock(st, Dock.Right);
                    gh.Children.Add(st);
                    gh.Children.Add(new TextBlock { Text = g.Title, FontWeight = FontWeight.Bold, FontSize = 14 });
                    gp.Children.Add(gh);
                    foreach (StyleOption o in g.Options)
                    {
                        if (o.InCheck) { if (o.Value) nA++; else nP++; }
                        StyleOption oo = o;
                        DockPanel row = new DockPanel { Margin = new Thickness(0, 1) };
                        StackPanel seg = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
                        foreach (bool a in new[] { false, true })
                        {
                            bool aa = a;
                            ToggleButton tb = new ToggleButton { Content = a ? Lang.T("Aggressiva") : Lang.T("Prudente"), IsChecked = oo.Value == a, FontSize = 12, Padding = new Thickness(8, 2) };
                            tb.Click += (s, e) => { oo.Value = aa; redraw(); };
                            seg.Children.Add(tb);
                        }
                        DockPanel.SetDock(seg, Dock.Right);
                        row.Children.Add(seg);
                        row.Children.Add(new TextBlock { Text = o.Label, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                        gp.Children.Add(row);
                    }
                    if (!coh && !string.IsNullOrEmpty(g.Why))
                        gp.Children.Add(new TextBlock { Text = g.Why, FontSize = 12, Foreground = Pal.B(Pal.OrangeText), TextWrapping = TextWrapping.Wrap });
                    groupPanel.Children.Add(new Border { Child = gp, Padding = new Thickness(10, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Pal.B(Pal.Border) });
                }
                int sel = nA == 0 ? 0 : nP == 0 ? 2 : 1;
                for (int i = 0; i < 3; i++) { cards[i].BorderThickness = new Thickness(i == sel ? 2 : 1); cards[i].BorderBrush = Pal.B(i == sel ? Pal.Azure : Pal.Border); }
                if (bad > 0)
                {
                    total.Text = Lang.F("Misto poco congruente: {0} gruppi con scelte opposte sullo stesso fenomeno. Puoi applicarlo, ma il resoconto del calcolo lo segnalerà.", bad);
                    totalBox.Background = Pal.B(Pal.A(60, Pal.Orange)); total.Foreground = Pal.B(Pal.Fore);
                }
                else
                {
                    total.Text = sel == 1 ? Lang.T("Misto coerente: ogni gruppo segue una sola logica.") : Lang.T("Stile puro: coerente.");
                    totalBox.Background = Pal.B(Pal.A(60, Pal.Green)); total.Foreground = Pal.B(Pal.Fore);
                }
            };
            redraw();
            bool apply = false;
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            Button bOk = new Button { Content = Lang.T("Applica"), MinWidth = 90 }; bOk.Classes.Add("pill"); bOk.Classes.Add("accent");
            Button bNo = new Button { Content = Lang.T("Annulla"), MinWidth = 90 }; bNo.Classes.Add("pill");
            bOk.Click += (s, e) => { apply = true; w.Close(); };
            bNo.Click += (s, e) => w.Close();
            buttons.Children.Add(bOk); buttons.Children.Add(bNo);
            root.Children.Add(buttons);
            w.Content = new Border { Padding = new Thickness(16), Child = new ScrollViewer { MaxHeight = 760, Content = root } };
            w.Opened += (s, e) => UiScale.Apply(w);
            // finestra principale (in E-LAYER ANALYZER questo pannello e' un UserControl dentro la finestra)
            Window owner = Dialogs.Owner(TopLevel.GetTopLevel((Visual)this) as Window);
            if (owner != null) await w.ShowDialog(owner);
            else
            {
                TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
                w.Closed += (s2, e2) => tcs.TrySetResult(true);
                w.Show();
                await tcs.Task;
            }
            if (apply)
            {
                applyingProfile = true;
                try
                {
                    foreach (StyleGroup g in groups) foreach (StyleOption o in g.Options) o.Set(o.Value);
                    PathModel.TrailLength = chkTrailLen.IsChecked == true;
                    PathModel.GrazingDuration = chkGrazing.IsChecked == true;
                    PathModel.BelowHorizon = chkBelow.IsChecked == true;
                    chkLayerRadar.IsChecked = true;
                    chkBeta.IsChecked = true;
                    PathModel.BetaFactor = true;
                }
                finally { applyingProfile = false; }
            }
            SyncProfile();
            if (apply && model != null) Recalc();
        }
    }
}
