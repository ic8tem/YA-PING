// YA-PING - Opzioni (bozzetto «Opzioni»): pagine a sinistra, campi a destra, bordi di 1 pixel.
// Stazione, Radio e audio (ingresso e uscita audio, PTT, CAT con rigctld), Modi e frequenze, Tratta e sciami.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using YAMS;
using YAPING.Audio;
using YAPING.Dsp;
using YAPING.Seq;

namespace YAPING
{
    public sealed class OptionsWindow : Window
    {
        readonly Config set;
        public bool Changed, AudioChanged, RigChanged;
        readonly ContentControl page = new ContentControl();
        readonly List<ToggleButton> nav = new List<ToggleButton>();
        readonly List<Action> commit = new List<Action>();

        /// <summary>Pagine, nella lingua di partenza: il nome serve anche ad aprirne una.</summary>
        public static readonly string[] Pagine = { "Stazione", "Radio e audio", "Modi e frequenze", "Macro", "Tratta e sciami", "Rotore", "Log e rete" };

        public OptionsWindow(Config settings, IResourceDictionary res, string pagina = null)
        {
            set = settings;
            foreach (var kv in res) Resources[kv.Key] = kv.Value;
            Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/PingStyles.axaml") });
            Title = "YA-PING - " + Lang.T("Opzioni");
            Width = 860; Height = 520; MinWidth = 640; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = PingTheme.B(PingTheme.Panel); Foreground = PingTheme.B(PingTheme.Fore);
            FontFamily = new FontFamily(PingTheme.Font); FontSize = 13;

            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), RowDefinitions = new RowDefinitions("*,Auto") };
            var left = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var leftB = new Border { BorderBrush = PingTheme.B(PingTheme.Line), BorderThickness = new Thickness(0, 0, 1, 0), Child = left };
            string[] names = Pagine;
            Func<Control>[] makers = { Station, RadioAudio, ModesFreq, Macros, PathShowers, Rotor, LogNet };
            var pages = new Control[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = new ToggleButton { Content = Lang.T(names[i]), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 8) };
                b.Classes.Add("seg");
                b.Click += (s, e) => { for (int j = 0; j < nav.Count; j++) nav[j].IsChecked = j == k; if (pages[k] == null) pages[k] = makers[k](); page.Content = pages[k]; };
                nav.Add(b); left.Children.Add(b);
            }
            g.Children.Add(leftB);
            var sv = new ScrollViewer { Content = page, Padding = new Thickness(18, 14) };
            Grid.SetColumn(sv, 1); g.Children.Add(sv);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
            var ok = new Button { Content = Lang.T("Salva") }; ok.Classes.Add("yp"); ok.Classes.Add("go");
            var no = new Button { Content = Lang.T("Annulla") }; no.Classes.Add("yp");
            ok.Click += (s, e) => { foreach (var c in commit) c(); Changed = true; Close(); };
            no.Click += (s, e) => Close();
            bar.Children.Add(ok); bar.Children.Add(no);
            var barB = new Border { BorderBrush = PingTheme.B(PingTheme.Line), BorderThickness = new Thickness(0, 1, 0, 0), Child = bar };
            Grid.SetRow(barB, 1); Grid.SetColumnSpan(barB, 2); g.Children.Add(barB);
            Content = g;
            int p0 = Math.Max(0, Array.IndexOf(names, pagina)); pages[p0] = makers[p0](); page.Content = pages[p0]; nav[p0].IsChecked = true;
        }

        static TextBlock L(string s) => new TextBlock { Text = Lang.T(s), VerticalAlignment = VerticalAlignment.Center, Foreground = PingTheme.B(PingTheme.Muted) };

        static TextBox Box(string v, double w = 230)
        {
            var t = new TextBox { Text = v, Width = w, HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(0), Background = PingTheme.B(PingTheme.Back), Foreground = PingTheme.B(PingTheme.Fore), BorderBrush = PingTheme.B(PingTheme.Edge) };
            return t;
        }

        // nell'elenco «predefinito» è il valore salvato in ya-ping.ini: si traduce solo quello che si vede
        static Avalonia.Controls.Templates.IDataTemplate Dispositivo() => new Avalonia.Controls.Templates.FuncDataTemplate<string>((d, ns) => new TextBlock { Text = d == "predefinito" ? Lang.T(d) : d });

        static Grid Form(params (string label, Control c)[] rows)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*"), RowSpacing = 6 };
            for (int i = 0; i < rows.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                // va a capo: nelle altre lingue è più lunga (Claude, 25/12/2026)
                var l = L(rows[i].label); l.TextWrapping = TextWrapping.Wrap; l.Margin = new Thickness(0, 0, 8, 0); Grid.SetRow(l, i); g.Children.Add(l);
                Grid.SetRow(rows[i].c, i); Grid.SetColumn(rows[i].c, 1); g.Children.Add(rows[i].c);
            }
            return g;
        }

        static TextBlock Note(string s) => new TextBlock { Text = Lang.T(s), TextWrapping = TextWrapping.Wrap, Foreground = PingTheme.B(PingTheme.Muted), Margin = new Thickness(0, 10, 0, 0), MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Left };

        Control Station()
        {
            var call = Box(set.Get("mio_nominativo", ""), 140);
            var loc = Box(set.Get("mio_locatore", MyGridFromYams()), 100);
            var it = new CheckBox { Content = Lang.T("Stazione italiana (MSK144 a 70,210 MHz)"), IsChecked = set.GetB("italia", true) }; it.Classes.Add("yp");
            var light = new CheckBox { Content = Lang.T("Tema chiaro"), IsChecked = set.GetB("tema_chiaro", false) }; light.Classes.Add("yp");
            commit.Add(() =>
            {
                set.Set("mio_nominativo", (call.Text ?? "").Trim().ToUpperInvariant());
                string l = (loc.Text ?? "").Trim().ToUpperInvariant();
                set.Set("mio_locatore", l);
                set.Set("italia", it.IsChecked == true);
                set.Set("tema_chiaro", light.IsChecked == true);
            });
            var p = new StackPanel { Spacing = 6 };
            p.Children.Add(Form(("Nominativo", call), ("Locatore (4 o 6 caratteri)", loc), ("", it), ("", light)));
            p.Children.Add(Note("Il locatore serve alle previsioni della tratta (calcoli di YA-MS). Se è vuoto si usa quello scritto nella grafica di YA-MS."));
            return p;
        }

        string MyGridFromYams()
        {
            try { return new Config(System.IO.Path.Combine(AppPaths.DataDir, "config.ini")).Get("mio_locator", ""); } catch { return ""; }
        }

        Control RadioAudio()
        {
            var devs = AudioInput.Devices();
            string cur = set.Get("audio_ingresso", "predefinito");
            if (!devs.Contains(cur)) devs.Add(cur);
            var cb = new ComboBox { ItemsSource = devs, SelectedItem = cur, Width = 320, ItemTemplate = Dispositivo() };
            var outs = AudioOutput.Devices();
            string curOut = set.Get("audio_uscita", "predefinito");
            if (!outs.Contains(curOut)) outs.Add(curOut);
            var cbOut = new ComboBox { ItemsSource = outs, SelectedItem = curOut, Width = 320, ItemTemplate = Dispositivo() };
            string[] pttNames = { Lang.T("VOX (nessun comando)"), Lang.T("RTS sulla porta seriale"), Lang.T("DTR sulla porta seriale"), Lang.T("CAT con Hamlib rigctld") };
            string[] pttKeys = { "Vox", "Rts", "Dtr", "Cat" };
            var ptt = new ComboBox { ItemsSource = pttNames, Width = 320, SelectedIndex = Math.Max(0, Array.IndexOf(pttKeys, set.Get("ptt", "Vox"))) };
            var ports = new System.Collections.Generic.List<string>(Rig.SerialPorts());
            string curPort = set.Get("ptt_porta", "");
            if (curPort != "" && !ports.Contains(curPort)) ports.Add(curPort);
            var port = new ComboBox { ItemsSource = ports, SelectedItem = curPort == "" ? null : curPort, Width = 200, PlaceholderText = ports.Count == 0 ? Lang.T("nessuna porta trovata") : Lang.T("scegli") };
            var cat = new CheckBox { Content = Lang.T("Frequenza alla radio con CAT (Hamlib rigctld)"), IsChecked = set.GetB("cat", false) }; cat.Classes.Add("yp");
            var host = Box(set.Get("cat_host", "127.0.0.1"), 160);
            var catPort = Box(set.Get("cat_porta", "4532"), 80);
            var delay = Box(set.Get("ptt_ritardo", "50"), 80);
            var wd = Box(set.Get("watchdog_min", "6"), 80);
            var agc = new CheckBox { Content = Lang.T("Ricorda di spegnere AGC e noise blanker nei modi meteor scatter"), IsChecked = set.GetB("ricorda_agc", true) }; agc.Classes.Add("yp");
            commit.Add(() =>
            {
                string d = cb.SelectedItem as string ?? "predefinito";
                if (d != set.Get("audio_ingresso", "predefinito")) AudioChanged = true;
                set.Set("audio_ingresso", d);
                set.Set("audio_uscita", cbOut.SelectedItem as string ?? "predefinito");
                string pk = pttKeys[Math.Max(0, ptt.SelectedIndex)];
                string pp = port.SelectedItem as string ?? "";
                if (pk != set.Get("ptt", "Vox") || pp != set.Get("ptt_porta", "") || (cat.IsChecked == true) != set.GetB("cat", false)
                    || (host.Text ?? "") != set.Get("cat_host", "127.0.0.1") || (catPort.Text ?? "") != set.Get("cat_porta", "4532")) RigChanged = true;
                set.Set("ptt", pk); set.Set("ptt_porta", pp);
                set.Set("cat", cat.IsChecked == true);
                set.Set("cat_host", (host.Text ?? "127.0.0.1").Trim());
                if (int.TryParse(catPort.Text, out int cp) && cp > 0 && cp < 65536) set.Set("cat_porta", cp);
                if (int.TryParse(delay.Text, out int dl)) set.Set("ptt_ritardo", Math.Max(0, Math.Min(1000, dl)));
                if (int.TryParse(wd.Text, out int w)) set.Set("watchdog_min", Math.Max(1, Math.Min(60, w)));
                set.Set("ricorda_agc", agc.IsChecked == true);
            });
            var p = new StackPanel { Spacing = 6 };
            p.Children.Add(Form(("Audio in ricezione", cb), ("Audio in trasmissione", cbOut), ("PTT", ptt), ("Porta seriale (RTS/DTR)", port), ("", cat),
                                ("Indirizzo di rigctld", host), ("Porta di rigctld", catPort), ("Ritardo PTT → audio (ms)", delay), ("Watchdog TX (minuti)", wd), ("", agc)));
            p.Children.Add(Note("YA-PING cattura a 48000 Hz e lavora a 12000 Hz; in trasmissione manda l'audio a 48000 Hz. Linux: PulseAudio/PipeWire, altrimenti ALSA; Windows: waveIn/waveOut (anche Windows 7); Mac: audio di sistema."));
            p.Children.Add(Note("CAT: YA-PING parla con rigctld di Hamlib (gratuito), da avviare a parte con il modello della radio, per esempio «rigctld -m 3073 -r COM5 -s 19200» per un IC-7300 (elenco dei modelli: rigctl -l). Con CAT YA-PING porta la radio sulla frequenza scelta e può usare il PTT del CAT."));
            p.Children.Add(Note("La trasmissione non parte mai da sola: serve «Abilita TX» premuto da te, nel periodo TX scelto. «Ferma TX» la interrompe subito. Il watchdog spegne «Abilita TX» se per quei minuti non tocchi niente. Su 40, 70 e 222 MHz la trasmissione è spenta di serie (Modi e frequenze)."));
            return p;
        }

        Control ModesFreq()
        {
            bool it = set.GetB("italia", true);
            var g = new Grid { ColumnSpacing = 6, RowSpacing = 4 };
            g.ColumnDefinitions.Add(new ColumnDefinition(70, GridUnitType.Pixel));
            foreach (var m in Bands.Modes) g.ColumnDefinitions.Add(new ColumnDefinition(100, GridUnitType.Pixel));
            g.ColumnDefinitions.Add(new ColumnDefinition(70, GridUnitType.Pixel));
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            g.Children.Add(L("MHz"));
            for (int j = 0; j < Bands.Modes.Length; j++) { var h = L(Bands.Modes[j].ToString()); Grid.SetColumn(h, j + 1); g.Children.Add(h); }
            var hTx = L("TX"); Grid.SetColumn(hTx, Bands.Modes.Length + 1); g.Children.Add(hTx);
            for (int i = 0; i < Bands.Mhz.Length; i++)
            {
                int mhz = Bands.Mhz[i];
                g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var l = L(mhz.ToString()); Grid.SetRow(l, i + 1); g.Children.Add(l);
                for (int j = 0; j < Bands.Modes.Length; j++)
                {
                    var m = Bands.Modes[j];
                    double f = set.GetD(Bands.Key(mhz, m), 0);
                    double d = Bands.DefaultFreq(mhz, m, it);
                    var tb = Box(f > 0 ? f.ToString("F3", CultureInfo.InvariantCulture) : "", 96);
                    tb.Watermark = d > 0 ? d.ToString("F3", CultureInfo.InvariantCulture) : Lang.T("a scelta");
                    Grid.SetRow(tb, i + 1); Grid.SetColumn(tb, j + 1); g.Children.Add(tb);
                    string key = Bands.Key(mhz, m);
                    commit.Add(() =>
                    {
                        string t = (tb.Text ?? "").Trim().Replace(',', '.');
                        if (t == "") set.Set(key, "");
                        else if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 1) set.Set(key, v);
                    });
                }
                var tx = new CheckBox { IsChecked = set.GetB("tx_" + mhz, Bands.TxDefault(mhz)) }; tx.Classes.Add("yp");
                ToolTip.SetTip(tx, Lang.F("Trasmissione permessa su {0} MHz (spenta di serie su 40, 70 e 222 MHz)", mhz));
                Grid.SetRow(tx, i + 1); Grid.SetColumn(tx, Bands.Modes.Length + 1); g.Children.Add(tx);
                commit.Add(() => set.Set("tx_" + mhz, tx.IsChecked == true));
            }
            var iscat = new ComboBox { ItemsSource = new[] { "A", "B" }, SelectedItem = set.Get("iscat", ""), Width = 80 };
            var rxhz = Box(set.GetD("rx_hz", 1500).ToString(CultureInfo.InvariantCulture), 80);
            var dftol = Box(set.GetD("df_tolleranza", 400).ToString(CultureInfo.InvariantCulture), 80);
            commit.Add(() =>
            {
                if (iscat.SelectedItem is string s) set.Set("iscat", s);
                if (double.TryParse(rxhz.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && r >= 200 && r <= 2800) set.Set("rx_hz", r);
                if (double.TryParse(dftol.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t >= 10 && t <= 1500) set.Set("df_tolleranza", t);
            });
            var p = new StackPanel { Spacing = 8 };
            p.Children.Add(g);
            p.Children.Add(Note("Frequenze di serie dal foglio europeo V3 (20/3/2025). Le caselle vuote usano il valore in grigio; dove è scritto «a scelta» la frequenza la scrivi tu."));
            p.Children.Add(Form(("ISCAT (vuoto: A fino a 70 MHz, B sopra)", iscat), ("Frequenza di ricezione MSK144 (Hz)", rxhz), ("Tolleranza in frequenza (Hz)", dftol)));
            return p;
        }

        // finestra Macros di MSHV (HvMakros): regione, tipo di scambio e due serie di sette messaggi (NBMODES, voci 148 e 427)
        Control Macros()
        {
            var cur = MsMacros.Load(k => set.Get(k, ""));
            ToggleButton[] Scelta(string[] nomi, int sel, Action cambia)
            {
                var l = new ToggleButton[nomi.Length];
                for (int i = 0; i < l.Length; i++)
                {
                    int k = i; l[i] = new ToggleButton { Content = Lang.T(nomi[i]), IsChecked = i == sel, Padding = new Thickness(10, 4) }; l[i].Classes.Add("seg");
                    l[i].Click += (s, e) => { for (int j = 0; j < l.Length; j++) l[j].IsChecked = j == k; cambia(); };
                }
                return l;
            }
            int Sel(ToggleButton[] l) { for (int i = 0; i < l.Length; i++) if (l[i].IsChecked == true) return i; return 0; }
            Control Riga(ToggleButton[] l) { var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 }; foreach (var b in l) r.Children.Add(b); return r; }

            var a = new TextBox[7]; var bb = new TextBox[7];
            ToggleButton[] reg = null, tipo = null;
            void SerieA() { var d = MsMacros.DefaultA(Sel(reg), (MacroKind)Sel(tipo)); for (int i = 0; i < 7; i++) a[i].Text = d[i]; }
            void SerieB() { var d = MsMacros.DefaultB(); for (int i = 0; i < 7; i++) bb[i].Text = d[i]; }
            reg = Scelta(new[] { "Regione 1", "Regione 2", "Regione 3" }, cur.Region, SerieA);
            tipo = Scelta(new[] { "Rapporto", "Locatore", "RSQ e numero" }, (int)cur.Kind, SerieA);
            var rsq = Box(cur.Rsq, 60); rsq.MaxLength = 3; var num = Box(cur.Serial.ToString(), 60); num.MaxLength = 3; var qrg = Box(cur.Qrg, 60); qrg.MaxLength = 3; qrg.Watermark = Lang.T("radio");
            ToolTip.SetTip(rsq, Lang.T("%R col tipo «RSQ e numero»: prima cifra da 1 a 5, le altre da 1 a 9 (di serie 599)"));
            ToolTip.SetTip(num, Lang.T("%N, mandato con tre cifre (001): sale di uno a ogni «Log QSO» col tipo «RSQ e numero»"));
            ToolTip.SetTip(qrg, Lang.T("%QRG: le tre cifre dei kHz dove ascolti, per esempio 370 per 144,370. Vuoto: quelle della frequenza di lavoro"));

            Control Serie(string titolo, TextBox[] caselle, string[] testi, Action diSerie, bool msk)
            {
                var g = new StackPanel { Spacing = 3 };
                g.Children.Add(new TextBlock { Text = titolo, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
                for (int i = 0; i < 7; i++)
                {
                    var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    var l = L("Tx" + (i + 1)); l.Width = 26;
                    var t = caselle[i] = Box(testi[i], 218); t.MaxLength = MsMacros.MaxLen; t.FontFamily = new FontFamily("Courier New, DejaVu Sans Mono, Consolas, Menlo, monospace");
                    void Anteprima()
                    {
                        string my = set.Get("mio_nominativo", ""); if (my == "") my = "MIO1ABC";
                        string loc = set.Get("mio_locatore", MyGridFromYams()); if (loc == "") loc = "JN70CN";
                        string dx = set.Get("dx_nominativo", ""); if (dx == "") dx = "K1ABC";
                        int.TryParse(num.Text, out int n);
                        var f = new MacroFields { MyCall = my, HisCall = dx, MyGrid = loc, Grid6 = !msk, Report = msk ? "+02" : Sel(tipo) == 2 ? rsq.Text : "26", Serial = n.ToString("000"), Qrg = string.IsNullOrWhiteSpace(qrg.Text) ? "370" : qrg.Text };
                        ToolTip.SetTip(t, Lang.F("In onda: {0}", MsSeq.Expand(t.Text, f)));
                    }
                    t.PointerEntered += (s, e) => Anteprima(); t.TextChanged += (s, e) => Anteprima();
                    r.Children.Add(l); r.Children.Add(t); g.Children.Add(r);
                }
                var d = new Button { Content = Lang.T("Rimetti quelle di serie"), Margin = new Thickness(32, 4, 0, 0) }; d.Classes.Add("yp"); d.Click += (s, e) => diSerie();
                g.Children.Add(d);
                return g;
            }
            var due = new WrapPanel { Orientation = Orientation.Horizontal };
            var sa = Serie("JTMS, FSK441, ISCAT, JT6M", a, cur.A, SerieA, false); sa.Margin = new Thickness(0, 0, 24, 8);
            due.Children.Add(sa); due.Children.Add(Serie("MSK144", bb, cur.B, SerieB, true));

            commit.Add(() =>
            {
                int.TryParse(num.Text, out int n);
                var m = new MsMacros { Region = Sel(reg), Kind = (MacroKind)Sel(tipo), A = new string[7], B = new string[7], Rsq = (rsq.Text ?? "").Trim(), Serial = Math.Max(1, n), Qrg = (qrg.Text ?? "").Trim() };
                string[] da = MsMacros.DefaultA(m.Region, m.Kind), db = MsMacros.DefaultB();
                for (int i = 0; i < 7; i++) { m.A[i] = string.IsNullOrWhiteSpace(a[i].Text) ? da[i] : a[i].Text; m.B[i] = string.IsNullOrWhiteSpace(bb[i].Text) ? db[i] : bb[i].Text; }
                m.Save((k, v) => set.Set(k, v));
            });
            var valori = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var c in new Control[] { L("TX RSQ"), rsq, L("Numero"), num, L("QRG (kHz)"), qrg }) valori.Children.Add(c);
            var p = new StackPanel { Spacing = 8 };
            p.Children.Add(Form(("Macro per regione", Riga(reg)), ("Scambio (non in MSK144)", Riga(tipo)), ("Valori", valori)));
            p.Children.Add(due);
            p.Children.Add(Note("%M mio nominativo · %T suo nominativo · %R rapporto (RST o RSQ) · %G4 e %G6 mio locatore · %QRG kHz di ascolto · %N numero progressivo · %O e %H suffisso mio e suo · %SO e %SH suffisso con la cifra"));
            p.Children.Add(Note("Cambiare regione o scambio rimette le macro di serie, come in MSHV. La finestra ha sei righe Tx: per chiamare CQ con la frequenza copia la Tx7 nella Tx6. In MSK144 un testo fuori dai messaggi standard può non essere trasmissibile."));
            return p;
        }

        Control PathShowers()
        {
            var p = new StackPanel { Spacing = 8 };
            p.Children.Add(Note("Le previsioni (HOT, lato consigliato, fascia delle 24 ore) usano i calcoli di YA-MS 1.8.35 di IC8TEM. " +
                "Tutte le scelte del calcolo, compreso l'angolo β di McKinley con il radiante fino a 20° (modificabile), sono nella grafica di YA-MS (pillola «YA-MS» in alto, o F2), linguetta Calcolo previsionale."));
            var b = new Button { Content = Lang.T("Mostra la grafica di YA-MS") }; b.Classes.Add("yp");
            b.Click += (s, e) => { Close(); MshvWindow.Current?.ShowYams(); };
            p.Children.Add(b);
            return p;
        }

        Control Rotor()
        {
            var prog = new ComboBox { ItemsSource = Array.ConvertAll(RotorLink.Names, Lang.T), Width = 200, SelectedIndex = Math.Max(0, Array.IndexOf(RotorLink.Keys, set.Get("rotore", ""))) };
            var host = Box(set.Get("rotore_host", "127.0.0.1"), 160);
            var port = Box(set.Get("rotore_porta", RotorLink.DefaultPort.ToString()), 80);
            var ask = new CheckBox { Content = Lang.T("Chiedi conferma prima di girare l'antenna"), IsChecked = set.GetB("rotore_conferma", true) }; ask.Classes.Add("yp");
            commit.Add(() =>
            {
                set.Set("rotore", RotorLink.Keys[Math.Max(0, prog.SelectedIndex)]);
                string h = (host.Text ?? "").Trim();
                set.Set("rotore_host", h == "" ? "127.0.0.1" : h);
                if (int.TryParse(port.Text, out int n) && n > 0 && n < 65536) set.Set("rotore_porta", n);
                set.Set("rotore_conferma", ask.IsChecked == true);
            });
            var p = new StackPanel { Spacing = 6 };
            p.Children.Add(Form(("Programma del rotore", prog), ("Indirizzo", host), ("Porta UDP", port), ("", ask)));
            p.Children.Add(Note("Nella Vista MSHV scegli «Diretta», «HOT A» o «HOT B»: YA-PING manda quell'azimut al programma del rotore. A è a sinistra e B a destra guardando verso il corrispondente: la tua A è la sua B."));
            p.Children.Add(Note("YA-ROT e PstRotator usano lo stesso messaggio, porta UDP 12000. In PstRotator accendi il controllo UDP; in YA-ROT è acceso di serie. Se girano tutti e due sullo stesso PC, dai loro porte diverse."));
            p.Children.Add(Note("L'antenna non gira mai da sola quando cambia il corrispondente, e con «Abilita TX» o «Accorda» accesi non si manda niente. Il rotore non risponde: YA-PING sa solo che il comando è partito."));
            return p;
        }
        Control LogNet() => Note("Log, PSK Reporter e chat KST: nelle prossime tappe del piano (2 e 5).");
    }
}
