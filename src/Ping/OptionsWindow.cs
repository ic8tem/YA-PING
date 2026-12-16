// YA-PING - Opzioni (bozzetto «Opzioni»): pagine a sinistra, campi a destra, bordi di 1 pixel.
// In questa versione: Stazione, Radio e audio (solo l'ingresso audio), Modi e frequenze, Tratta e sciami.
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

namespace YAPING
{
    public sealed class OptionsWindow : Window
    {
        readonly Config set;
        public bool Changed, AudioChanged;
        readonly ContentControl page = new ContentControl();
        readonly List<ToggleButton> nav = new List<ToggleButton>();
        readonly List<Action> commit = new List<Action>();

        public OptionsWindow(Config settings, IResourceDictionary res)
        {
            set = settings;
            foreach (var kv in res) Resources[kv.Key] = kv.Value;
            Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/PingStyles.axaml") });
            Title = "YA-PING - Opzioni";
            Width = 860; Height = 520; MinWidth = 640; MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = PingTheme.B(PingTheme.Panel); Foreground = PingTheme.B(PingTheme.Fore);
            FontFamily = new FontFamily(PingTheme.Font); FontSize = 13;

            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), RowDefinitions = new RowDefinitions("*,Auto") };
            var left = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var leftB = new Border { BorderBrush = PingTheme.B(PingTheme.Line), BorderThickness = new Thickness(0, 0, 1, 0), Child = left };
            string[] names = { "Stazione", "Radio e audio", "Modi e frequenze", "Tratta e sciami", "Rotore", "Log e rete" };
            Func<Control>[] makers = { Station, RadioAudio, ModesFreq, PathShowers, Rotor, LogNet };
            var pages = new Control[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = new ToggleButton { Content = names[i], HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 8) };
                b.Classes.Add("seg");
                b.Click += (s, e) => { for (int j = 0; j < nav.Count; j++) nav[j].IsChecked = j == k; if (pages[k] == null) pages[k] = makers[k](); page.Content = pages[k]; };
                nav.Add(b); left.Children.Add(b);
            }
            g.Children.Add(leftB);
            var sv = new ScrollViewer { Content = page, Padding = new Thickness(18, 14) };
            Grid.SetColumn(sv, 1); g.Children.Add(sv);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12) };
            var ok = new Button { Content = "Salva" }; ok.Classes.Add("yp"); ok.Classes.Add("go");
            var no = new Button { Content = "Annulla" }; no.Classes.Add("yp");
            ok.Click += (s, e) => { foreach (var c in commit) c(); Changed = true; Close(); };
            no.Click += (s, e) => Close();
            bar.Children.Add(ok); bar.Children.Add(no);
            var barB = new Border { BorderBrush = PingTheme.B(PingTheme.Line), BorderThickness = new Thickness(0, 1, 0, 0), Child = bar };
            Grid.SetRow(barB, 1); Grid.SetColumnSpan(barB, 2); g.Children.Add(barB);
            Content = g;
            pages[0] = Station(); page.Content = pages[0]; nav[0].IsChecked = true;
        }

        static TextBlock L(string s) => new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center, Foreground = PingTheme.B(PingTheme.Muted) };

        static TextBox Box(string v, double w = 230)
        {
            var t = new TextBox { Text = v, Width = w, HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(0), Background = PingTheme.B(PingTheme.Back), Foreground = PingTheme.B(PingTheme.Fore), BorderBrush = PingTheme.B(PingTheme.Edge) };
            return t;
        }

        static Grid Form(params (string label, Control c)[] rows)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*"), RowSpacing = 6 };
            for (int i = 0; i < rows.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var l = L(rows[i].label); Grid.SetRow(l, i); g.Children.Add(l);
                Grid.SetRow(rows[i].c, i); Grid.SetColumn(rows[i].c, 1); g.Children.Add(rows[i].c);
            }
            return g;
        }

        static TextBlock Note(string s) => new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = PingTheme.B(PingTheme.Muted), Margin = new Thickness(0, 10, 0, 0), MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Left };

        Control Station()
        {
            var call = Box(set.Get("mio_nominativo", ""), 140);
            var loc = Box(set.Get("mio_locatore", MyGridFromYams()), 100);
            var it = new CheckBox { Content = "Stazione italiana (MSK144 a 70,210 MHz)", IsChecked = set.GetB("italia", true) }; it.Classes.Add("yp");
            var light = new CheckBox { Content = "Tema chiaro", IsChecked = set.GetB("tema_chiaro", false) }; light.Classes.Add("yp");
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
            p.Children.Add(Note("Il locatore serve alle previsioni della tratta (calcoli di YA-MS). Se è vuoto si usa quello scritto nella finestra Tratta e sciami."));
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
            var cb = new ComboBox { ItemsSource = devs, SelectedItem = cur, Width = 320 };
            var radio = Box("", 230); radio.IsEnabled = false; radio.Watermark = "tappa 2: CAT";
            var port = Box("", 230); port.IsEnabled = false; port.Watermark = "tappa 2";
            var ptt = Box("", 230); ptt.IsEnabled = false; ptt.Watermark = "tappa 2";
            var txa = Box("", 230); txa.IsEnabled = false; txa.Watermark = "tappa 2: trasmissione";
            var agc = new CheckBox { Content = "Ricorda di spegnere AGC e noise blanker nei modi meteor scatter", IsChecked = set.GetB("ricorda_agc", true) }; agc.Classes.Add("yp");
            commit.Add(() =>
            {
                string d = cb.SelectedItem as string ?? "predefinito";
                if (d != set.Get("audio_ingresso", "predefinito")) AudioChanged = true;
                set.Set("audio_ingresso", d);
                set.Set("ricorda_agc", agc.IsChecked == true);
            });
            var p = new StackPanel { Spacing = 6 };
            p.Children.Add(Form(("Radio", radio), ("Porta", port), ("PTT", ptt), ("Audio in ricezione", cb), ("Audio in trasmissione", txa), ("", agc)));
            p.Children.Add(Note("YA-PING cattura a 48000 Hz e lavora a 12000 Hz. Linux: PulseAudio/PipeWire, altrimenti ALSA; Windows: waveIn (anche Windows 7); Mac: ingresso di sistema. " +
                                "CAT, PTT e trasmissione arrivano con la tappa 2: questa versione non trasmette mai."));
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
                    tb.Watermark = d > 0 ? d.ToString("F3", CultureInfo.InvariantCulture) : "a scelta";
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
                ToolTip.SetTip(tx, "Trasmissione permessa su " + mhz + " MHz (spenta di serie su 40, 70 e 222 MHz)");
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

        Control PathShowers()
        {
            var p = new StackPanel { Spacing = 8 };
            p.Children.Add(Note("Le previsioni (HOT, lato consigliato, fascia delle 24 ore) usano i calcoli di YA-MS 1.8.35 di IC8TEM. " +
                "Tutte le scelte del calcolo, compreso l'angolo β di McKinley con il radiante fino a 20° (modificabile), sono nella finestra Tratta e sciami, pagina delle previsioni."));
            var b = new Button { Content = "Apri Tratta e sciami" }; b.Classes.Add("yp");
            b.Click += (s, e) => { try { var w = YAMS.MainWindow.Current; if (w == null || !w.IsVisible) { w = new YAMS.MainWindow(); w.Show(); } else w.Activate(); } catch { } };
            p.Children.Add(b);
            return p;
        }

        Control Rotor() => Note("Rotore: in una prossima versione. YA-PING chiederà sempre conferma e non girerà mai l'antenna durante la trasmissione.");
        Control LogNet() => Note("Log, PSK Reporter e chat KST: nelle prossime tappe del piano (2 e 5).");
    }
}
