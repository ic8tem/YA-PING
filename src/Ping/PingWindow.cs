// YA-PING - finestra principale A (bozzetto approvato da IC8TEM il 13/12/2026, applicato alla lettera):
// righe da 40 e 38 pixel (frequenza, bande, modi; tratta e HOT), display dei ping, decodifiche e messaggi, fascia delle 24 ore.
// Grafica unica: su schermi piccoli (1024x768, 1024x600) e' la stessa disposizione che si stringe.
// Tappa 1 del piano: solo ricezione e decodifica. La trasmissione non c'e' ancora (tappa 2) e non parte mai da sola.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using YAMS;
using YAPING.Audio;
using YAPING.Dsp;

namespace YAPING
{
    public sealed class DecodeRow
    {
        public string Utc, Db, T, Hz, Msg, Width;
        public bool ToMe;
        public bool IsTx, OnAir;          // riga del messaggio trasmesso (rossa); OnAir: in onda adesso
        public string Side = "";           // lato HOT (A/B) per le righe del corrispondente
        public double TSec;
        public string Text => $"{Utc,-6}  {Db,3}  {T,4}  {Hz,4}  {Msg}";

        /// <summary>Colonne di MSHV per modo: MSK144 (ora, t, larghezza, dB, -, DF, messaggio...), FSK441/JTMS (ora, t, ms, dB, rpt, DF,
        /// messaggio, f0), ISCAT (ora, sync, dB, t, DF, fdot, messaggio...), JT6M (ora, t, larghezza, dB, DF, messaggio, tipo, f0).</summary>
        public static DecodeRow From(MsMode m, MsDecode d, string myCall)
        {
            string[] c = d.Columns ?? new string[0];
            string G(int i) => i < c.Length ? c[i] : "";
            var r = new DecodeRow { Utc = G(0) };
            switch (m)
            {
                case MsMode.MSK144: r.T = G(1); r.Width = G(2); r.Db = G(3); r.Hz = G(5); r.Msg = G(6); break;
                case MsMode.FSK441: case MsMode.JTMS: r.T = G(1); r.Width = G(2); r.Db = G(3); r.Hz = G(5); r.Msg = G(6); break;
                case MsMode.ISCAT: r.Db = G(2); r.T = G(3); r.Hz = G(4); r.Msg = G(6); break;
                case MsMode.JT6M: r.T = G(1); r.Width = G(2); r.Db = G(3); r.Hz = G(4); r.Msg = G(5); break;
            }
            r.Msg = (r.Msg ?? "").Replace('\n', ' ').Trim();
            double.TryParse(r.T, NumberStyles.Float, CultureInfo.InvariantCulture, out r.TSec);
            if (!string.IsNullOrWhiteSpace(myCall))
                r.ToMe = (" " + r.Msg + " ").Contains(" " + myCall.Trim().ToUpperInvariant() + " ");
            return r;
        }
    }

    public sealed class PingWindow : Window
    {
        public static PingWindow Current;
        readonly Config set;               // data/ya-ping.ini (impostazioni di YA-PING)
        readonly string dataDir;
        readonly RxEngine rx = new RxEngine();
        AudioInput audio;
        int bandMhz = 144;
        MsMode mode = MsMode.MSK144;
        int txFirst = 1;
        PathForecast forecast;
        bool forecastRunning;

        // controlli
        Grid root;
        TextBlock lblFreq, lblClock, lblPeriod, lblTxPer, lblDist, lblDirect, lblHotA, lblHotB, lblDxPoints, lblShower, lblStatus, lblQsoInfo, lblLevel;
        TextBox txtDxCall, txtDxGrid;
        readonly Dictionary<int, ToggleButton> bandBtns = new Dictionary<int, ToggleButton>();
        readonly Dictionary<MsMode, ToggleButton> modeBtns = new Dictionary<MsMode, ToggleButton>();
        CheckBox chkZap, chkNb2;
        PingDisplay ping;
        HotBar24 bar24;
        ListBox decList;
        readonly ObservableCollection<DecodeRow> decodes = new ObservableCollection<DecodeRow>();
        readonly ToggleButton[] steps = new ToggleButton[5];
        readonly TextBlock[] txMsg = new TextBlock[6];
        Border qsoPanel;
        ColumnDefinition qsoCol;
        RowDefinition pingRow, dayRow;
        DispatcherTimer timer;
        readonly List<SpecColumn> pendingCols = new List<SpecColumn>();
        DateTime shownPeriod = DateTime.MinValue;
        bool wavMode;
        // stato ricezione/trasmissione (bozzetto RX/TX): in questa versione la trasmissione non esiste, si vede solo con --prova-tx
        TextBlock lblPerState, lblYams;
        Border perFill;
        StackPanel toolsPanel;
        Button bTx, bStop;
        readonly TextBlock[] txNote = new TextBlock[6];
        int curStep;
        bool txEnabled, txNow;
        DateTime lastTxPeriod = DateTime.MinValue;
        readonly DateTime openedAt = DateTime.UtcNow;

        public PingWindow()
        {
            Current = this;
            dataDir = AppPaths.DataDir;
            set = new Config(Path.Combine(dataDir, "ya-ping.ini"));
            PingTheme.Set(set.GetB("tema_chiaro", false));
            ApplyResources();
            Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/PingStyles.axaml") });
            Title = "YA-PING " + AppPaths.Version + " - meteor scatter - " + Lang.T("a cura di Costantino IC8TEM");
            try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://YA-PING/src/Assets/ya-ping.png"))); } catch { }
            Width = Math.Max(1000, set.GetD("larghezza", 1366)); Height = Math.Max(700, set.GetD("altezza", 768));
            MinWidth = 800; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontSize = 13;
            FontFamily = new FontFamily(PingTheme.Font);

            bandMhz = (int)set.GetD("banda", 144);
            if (Array.IndexOf(Bands.Mhz, bandMhz) < 0) bandMhz = 144;
            Enum.TryParse(set.Get("modo", "MSK144"), out mode);
            txFirst = (int)set.GetD("tx_periodo", 1);

            Build();
            LoadPathSettings();
            ApplyBandMode(false);

            rx.Zap = chkZap.IsChecked == true; rx.Nb2 = chkNb2.IsChecked == true;
            rx.Column += c => { lock (pendingCols) pendingCols.Add(c); };
            rx.Decoded += (start, m, list, ms) => Dispatcher.UIThread.Post(() => OnDecoded(start, m, list, ms));
            rx.Status += s => Dispatcher.UIThread.Post(() => lblStatus.Text = s);

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => Tick();
            timer.Start();

            Opened += (s, e) =>
            {
                // mai piu' grande dello schermo (1024x768, 1024x600): la stessa disposizione A si stringe
                try
                {
                    var sc = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                    if (sc != null)
                    {
                        var wa = sc.WorkingArea; double k = sc.Scaling > 0 ? sc.Scaling : 1;
                        double mw = wa.Width / k, mh = wa.Height / k;
                        if (Width > mw || Height > mh) { Width = Math.Min(Width, mw); Height = Math.Min(Height, mh); Position = new PixelPoint(wa.X, wa.Y); }
                    }
                }
                catch { }
                try { CallDb.StartLoad(dataDir); } catch { }
                if (Program.PingWav == null) StartAudio();
                RecalcForecast();
                if (string.IsNullOrWhiteSpace(set.Get("mio_nominativo", "")) || string.IsNullOrWhiteSpace(MyGrid()))
                    lblStatus.Text = "Scrivi nominativo e locatore in Opzioni > Stazione";
            };
            Closing += (s, e) =>
            {
                timer.Stop();
                audio?.Stop();
                if (WindowState == WindowState.Normal) { set.Set("larghezza", Width); set.Set("altezza", Height); }
                SaveSettings();
                try { YAMS.MainWindow.Current?.Close(); } catch { }
            };
            SizeChanged += (s, e) => Relayout();
        }

        void ApplyResources()
        {
            Resources["PBack"] = PingTheme.B(PingTheme.Back); Resources["PPanel"] = PingTheme.B(PingTheme.Panel);
            Resources["PHead"] = PingTheme.B(PingTheme.Head); Resources["PLine"] = PingTheme.B(PingTheme.Line);
            Resources["PEdge"] = PingTheme.B(PingTheme.Edge); Resources["PKey"] = PingTheme.B(PingTheme.Key);
            Resources["PFore"] = PingTheme.B(PingTheme.Fore); Resources["PMuted"] = PingTheme.B(PingTheme.Muted);
            Resources["PWest"] = PingTheme.B(PingTheme.West); Resources["PEast"] = PingTheme.B(PingTheme.East);
            Resources["POk"] = PingTheme.B(PingTheme.Ok); Resources["PSel"] = PingTheme.B(PingTheme.Sel);
            Resources["PSelFore"] = PingTheme.B(PingTheme.SelFore); Resources["PInk"] = PingTheme.B(PingTheme.Ink);
            Background = PingTheme.B(PingTheme.Back);
            Foreground = PingTheme.B(PingTheme.Fore);
        }

        // ------------------------------------------------------------------ costruzione
        static TextBlock T(string s, IBrush fg = null, double size = 0, FontWeight w = FontWeight.Normal)
        {
            var t = new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center, FontWeight = w };
            if (fg != null) t.Foreground = fg;
            if (size > 0) t.FontSize = size;
            return t;
        }

        static Button Btn(string s, string tip = null, bool go = false)
        {
            var b = new Button { Content = s, VerticalAlignment = VerticalAlignment.Center };
            b.Classes.Add("yp"); if (go) b.Classes.Add("go");
            if (tip != null) ToolTip.SetTip(b, tip);
            return b;
        }

        static Border HLine() => new Border { Height = 1, Background = PingTheme.B(PingTheme.Line) };

        void Build()
        {
            root = new Grid();
            root.RowDefinitions = new RowDefinitions("40,38,236,*,118");
            pingRow = root.RowDefinitions[2]; dayRow = root.RowDefinitions[4];

            // ---- riga 1: frequenza, bande, modi, periodo, TX; a destra KST, Sked, Log, Opzioni, ora UTC
            var top = new DockPanel { Background = PingTheme.B(PingTheme.Head), LastChildFill = true };
            var topL = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(8, 0, 0, 0) };
            lblFreq = T("144.360", null, 22, FontWeight.SemiBold);
            lblFreq.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(lblFreq, "Frequenza di lavoro (clic per cambiarla)");
            lblFreq.PointerPressed += async (s, e) => await EditFreq();
            topL.Children.Add(lblFreq);
            var bands = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (int mhz in Bands.Mhz)
            {
                int m = mhz;
                var b = new ToggleButton { Content = mhz.ToString(), VerticalAlignment = VerticalAlignment.Center };
                b.Classes.Add("seg");
                b.Click += (s, e) => { bandMhz = m; ApplyBandMode(true); };
                ToolTip.SetTip(b, mhz + " MHz" + (Bands.TxDefault(mhz) ? "" : " (trasmissione spenta di serie)"));
                bandBtns[mhz] = b; bands.Children.Add(b);
            }
            topL.Children.Add(bands);
            var modes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var md in Bands.Modes)
            {
                var mm = md;
                var b = new ToggleButton { Content = md.ToString(), VerticalAlignment = VerticalAlignment.Center };
                b.Classes.Add("seg");
                b.Click += (s, e) => { mode = mm; ApplyBandMode(true); };
                modeBtns[md] = b; modes.Children.Add(b);
            }
            topL.Children.Add(modes);
            lblPeriod = T("15 s", null, 0, FontWeight.SemiBold); lblPeriod.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(lblPeriod, "Durata del periodo (clic: 15 o 30 secondi)");
            lblPeriod.PointerPressed += (s, e) => { rx.PeriodSec = rx.PeriodSec == 15 ? 30 : 15; set.Set(PeriodKey(), rx.PeriodSec); ApplyPeriod(); };
            lblTxPer = T("TX 1°", null, 0, FontWeight.SemiBold); lblTxPer.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(lblTxPer, "Periodo di trasmissione: primo o secondo (clic per cambiarlo)");
            lblTxPer.PointerPressed += (s, e) => { txFirst = txFirst == 1 ? 2 : 1; lblTxPer.Text = "TX " + txFirst + "°"; };
            topL.Children.Add(lblPeriod); topL.Children.Add(lblTxPer);

            var topR = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Right };
            // sotto l'ora: barra del periodo e stato (RX/TX, 1° o 2°, secondi che mancano); verde in ricezione, rosso in trasmissione
            var perBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Right };
            var perBar = new Border { Width = 18, Height = 4, Background = PingTheme.B(PingTheme.Line), VerticalAlignment = VerticalAlignment.Center };
            perFill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = PingTheme.B(PingTheme.Ok) };
            perBar.Child = perFill;
            lblPerState = T("", PingTheme.B(PingTheme.Ok), 10, FontWeight.SemiBold);
            ToolTip.SetTip(perBox, "Periodo in corso: ricezione (verde) o trasmissione (rosso), primo o secondo, secondi che mancano");
            perBox.Children.Add(perBar); perBox.Children.Add(lblPerState);
            var bTratta = SegLink("Tratta", "Tratta e sciami: la finestra completa di YA-MS (previsioni, radar, efficienza)");
            bTratta.Click += (s, e) => OpenPathWindow();
            var bKst = SegLink("KST", "Chat KST: tappa 5 del piano, non ancora disponibile"); bKst.IsEnabled = false;
            var bSked = SegLink("Sked", "Agenda degli sked: tappa 5 del piano, non ancora disponibile"); bSked.IsEnabled = false;
            var bLog = SegLink("Log", "Log dei collegamenti: tappa 2 del piano, non ancora disponibile"); bLog.IsEnabled = false;
            var bOpt = SegLink("Opzioni", "Stazione, audio, modi e frequenze, tratta e sciami");
            bOpt.Click += async (s, e) => await OpenOptions();
            lblClock = T("00:00:00", null, 18, FontWeight.SemiBold); lblClock.Margin = new Thickness(10, 0, 0, 0);
            var clockBox = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            lblClock.Margin = new Thickness(0); lblClock.HorizontalAlignment = HorizontalAlignment.Right;
            clockBox.Children.Add(lblClock); clockBox.Children.Add(perBox);
            foreach (var c in new Control[] { bTratta, bKst, bSked, bLog, bOpt, clockBox }) topR.Children.Add(c);
            DockPanel.SetDock(topR, Dock.Right);
            top.Children.Add(topR);
            top.Children.Add(new ScrollViewer { Content = topL, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            AddRow(top, 0, true);

            // ---- riga 2: DX, locatore, distanza, direzioni, HOT; a destra lo sciame principale
            var path = new DockPanel { LastChildFill = true };
            var pathL = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(8, 0, 0, 0) };
            txtDxCall = new TextBox { Width = 92, FontSize = 16, FontWeight = FontWeight.Bold, Watermark = "DX", VerticalAlignment = VerticalAlignment.Center };
            txtDxCall.Classes.Add("flat");
            txtDxGrid = new TextBox { Width = 64, Watermark = "locatore", VerticalAlignment = VerticalAlignment.Center };
            txtDxGrid.Classes.Add("flat");
            ToolTip.SetTip(txtDxCall, "Nominativo del corrispondente (doppio clic su una decodifica per prenderlo da lì)");
            ToolTip.SetTip(txtDxGrid, "Locatore del corrispondente: serve alla previsione della tratta");
            txtDxCall.LostFocus += (s, e) => OnDxChanged();
            txtDxGrid.LostFocus += (s, e) => OnDxChanged();
            txtDxCall.KeyDown += (s, e) => { if (e.Key == Key.Enter) OnDxChanged(); };
            txtDxGrid.KeyDown += (s, e) => { if (e.Key == Key.Enter) OnDxChanged(); };
            lblDist = T(""); lblDirect = T("", PingTheme.B(PingTheme.Muted));
            lblHotA = T("", PingTheme.B(PingTheme.West)); lblHotB = T("", PingTheme.B(PingTheme.East));
            lblDxPoints = T("", PingTheme.B(PingTheme.Muted));
            foreach (var c in new Control[] { txtDxCall, txtDxGrid, lblDist, lblDirect, lblHotA, lblHotB, lblDxPoints }) pathL.Children.Add(c);
            lblShower = T(""); lblShower.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(lblShower, Dock.Right);
            path.Children.Add(lblShower);
            path.Children.Add(new ScrollViewer { Content = pathL, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            AddRow(path, 1, true);

            // ---- riga 3: display dei ping con ZAP e NB2 (come NBMODES) e il livello dell'audio
            var pingHost = new Grid();
            ping = new PingDisplay();
            pingHost.Children.Add(ping);
            var tools = toolsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 2, 0, 0) };
            chkZap = new CheckBox { Content = "ZAP", IsChecked = set.GetB("zap", false) }; chkZap.Classes.Add("yp");
            ToolTip.SetTip(chkZap, "ZAP delle portanti: le portanti fisse (birdie, spurie) fra 200 e 2800 Hz si riconoscono dallo spettro medio degli ultimi secondi e si tolgono con filtri notch stretti, al massimo 4 (come NBMODES). In MSK144 agisce anche il notch del decoder MSHV.");
            chkNb2 = new CheckBox { Content = "NB2", IsChecked = set.GetB("nb2", false) }; chkNb2.Classes.Add("yp");
            ToolTip.SetTip(chkNb2, "NB2 che risparmia i ping: si azzerano solo gli impulsi brevi (fino a circa 8 ms) molto sopra il rumore; un ping, lungo decine di millisecondi, non si tocca (come NBMODES).");
            chkZap.IsCheckedChanged += (s, e) => { rx.Zap = chkZap.IsChecked == true; rx.ResetCleaner(); ApplyDecoderOptions(); set.Set("zap", rx.Zap); };
            chkNb2.IsCheckedChanged += (s, e) => { rx.Nb2 = chkNb2.IsChecked == true; rx.ResetCleaner(); ApplyDecoderOptions(); set.Set("nb2", rx.Nb2); };
            lblLevel = T("", PingTheme.B(PingTheme.Muted), 12);
            var bWav = Btn("Apri WAV", "Decodifica un file WAV (mono, 16 bit, 12000 o 11025 Hz)"); bWav.Padding = new Thickness(8, 2);
            bWav.Click += async (s, e) => await OpenWav();
            var bLive = Btn("Ascolta", "Torna all'audio dal vivo"); bLive.Padding = new Thickness(8, 2);
            bLive.Click += (s, e) => { wavMode = false; StartAudio(); };
            foreach (var c in new Control[] { chkZap, chkNb2, lblLevel, bWav, bLive }) tools.Children.Add(c);
            pingHost.Children.Add(tools);
            AddRow(pingHost, 2, true);

            // ---- riga 4: decodifiche (a sinistra) e messaggi del QSO (a destra)
            var mid = new Grid();
            mid.ColumnDefinitions = new ColumnDefinitions("*,520");
            qsoCol = mid.ColumnDefinitions[1];
            var decPanel = new DockPanel { Background = PingTheme.B(PingTheme.Panel) };
            var head = T(Fmt("UTC", "dB", "T", "Hz", "Messaggio"), PingTheme.B(PingTheme.Muted), 14);
            head.FontFamily = new FontFamily(PingTheme.Mono); head.Margin = new Thickness(8, 4, 0, 2);
            DockPanel.SetDock(head, Dock.Top);
            decPanel.Children.Add(head);
            decList = new ListBox { ItemsSource = decodes };
            decList.Classes.Add("dec");
            decList.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<DecodeRow>((r, ns) =>
            {
                var b = new Border { Padding = new Thickness(0), Margin = new Thickness(-8, 0), };
                var g = new DockPanel();
                var t = new TextBlock { FontFamily = new FontFamily(PingTheme.Mono), FontSize = 14, Padding = new Thickness(8, 2), TextTrimming = TextTrimming.CharacterEllipsis };
                t.Foreground = PingTheme.B(PingTheme.Fore);
                if (r != null && r.IsTx)
                {
                    // messaggio trasmesso: rosso, sopra una riga tratteggiata, cosi' il QSO si legge in ordine
                    t.Text = "TX " + r.Utc + "  " + r.Msg + (r.OnAir ? "   ← in onda" : "");
                    t.FontFamily = new FontFamily(PingTheme.Font); t.FontSize = 12; t.Foreground = PingTheme.B(PingTheme.Red);
                    b.BorderBrush = PingTheme.B(PingTheme.Mix(PingTheme.Red, PingTheme.Panel, 0.5)); b.BorderThickness = new Thickness(0, 1, 0, 0);
                    if (r.OnAir) b.Background = PingTheme.B(PingTheme.TxRow);
                }
                else if (r != null)
                {
                    t.Text = Fmt(r.Utc, r.Db, r.T, r.Hz, r.Msg);
                    if (r.ToMe) b.Background = PingTheme.B(PingTheme.Me);
                    if (r.Side != "")
                    {
                        var tag = new Border { Background = PingTheme.B(r.Side == "A" ? PingTheme.West : PingTheme.East), CornerRadius = new CornerRadius(2), Padding = new Thickness(4, 0), Margin = new Thickness(4, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock { Text = r.Side, FontSize = 11, Foreground = PingTheme.B(PingTheme.Ink) } };
                        ToolTip.SetTip(tag, "Lato HOT " + r.Side + " (dalla previsione di YA-MS per quell'ora)");
                        DockPanel.SetDock(tag, Dock.Right); g.Children.Add(tag);
                    }
                }
                g.Children.Add(t);
                b.Child = g;
                return b;
            });
            decList.DoubleTapped += (s, e) => { if (decList.SelectedItem is DecodeRow r) TakeDx(r); };
            decPanel.Children.Add(decList);
            mid.Children.Add(decPanel);

            qsoPanel = new Border { BorderBrush = PingTheme.B(PingTheme.Line), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(8, 6) };
            Grid.SetColumn(qsoPanel, 1);
            var qso = new StackPanel { Spacing = 6 };
            var stepGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*") };
            string[] stepNames = { "Chiamata", "Rapporto", "R+rapporto", "RR73", "73" };
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                steps[i] = new ToggleButton { Content = stepNames[i] };
                steps[i].Classes.Add("step");
                steps[i].Click += (s, e) => SelectStep(k);
                Grid.SetColumn(steps[i], i);
                stepGrid.Children.Add(steps[i]);
            }
            qso.Children.Add(stepGrid);
            var txGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("16,*,64"), RowDefinitions = new RowDefinitions("24,24,24,24,24,24") };
            for (int i = 0; i < 6; i++)
            {
                var n = T((i + 1).ToString(), PingTheme.B(PingTheme.West), 14, FontWeight.Bold); n.FontFamily = new FontFamily(PingTheme.Mono);
                txMsg[i] = T("", null, 14); txMsg[i].FontFamily = new FontFamily(PingTheme.Mono);
                Grid.SetRow(n, i); Grid.SetRow(txMsg[i], i); Grid.SetColumn(txMsg[i], 1);
                txNote[i] = T("", PingTheme.B(PingTheme.West), 11); Grid.SetRow(txNote[i], i); Grid.SetColumn(txNote[i], 2);
                txGrid.Children.Add(n); txGrid.Children.Add(txMsg[i]); txGrid.Children.Add(txNote[i]);
            }
            qso.Children.Add(txGrid);
            var btns = new WrapPanel { Orientation = Orientation.Horizontal };
            bTx = Btn("Abilita TX", "La trasmissione arriva con la tappa 2 (CAT, sequenza, log). In questa versione YA-PING solo riceve e decodifica: non trasmette mai.", true);
            bTx.IsEnabled = false;
            bStop = Btn("Ferma", "Ferma la decodifica in corso e svuota l'elenco");
            bStop.Click += (s, e) => { if (txNow) { txEnabled = false; return; } decodes.Clear(); bar24.Pings.Clear(); bar24.InvalidateVisual(); };
            var bLogQ = Btn("Log QSO", "Tappa 2 del piano"); bLogQ.IsEnabled = false;
            var bCq = Btn("Rientro CQ", "Tappa 2 del piano"); bCq.IsEnabled = false;
            foreach (var b in new[] { bTx, bStop, bLogQ, bCq }) { b.Margin = new Thickness(0, 0, 8, 4); btns.Children.Add(b); }
            qso.Children.Add(btns);
            lblYams = T("", PingTheme.B(PingTheme.Muted), 12); lblYams.TextWrapping = TextWrapping.Wrap;
            ToolTip.SetTip(lblYams, "I calcoli di YA-MS (HOT, sciami, fascia delle 24 ore) non si fanno mai durante una decodifica; quando c'e' la trasmissione si fanno nei periodi TX, col decoder fermo. Il rotore non gira mai in trasmissione.");
            qso.Children.Add(lblYams);
            lblQsoInfo = T("", PingTheme.B(PingTheme.Muted)); lblQsoInfo.TextWrapping = TextWrapping.Wrap;
            qso.Children.Add(lblQsoInfo);
            lblStatus = T("", PingTheme.B(PingTheme.Muted), 12); lblStatus.TextWrapping = TextWrapping.Wrap;
            qso.Children.Add(lblStatus);
            qsoPanel.Child = new ScrollViewer { Content = qso, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            mid.Children.Add(qsoPanel);
            AddRow(mid, 3, true);

            // ---- riga 5: fascia delle 24 ore
            bar24 = new HotBar24();
            AddRow(bar24, 4, false);
            Content = root;
            SelectStep(0);
        }

        static string Fmt(string utc, string db, string t, string hz, string msg) =>
            string.Format(CultureInfo.InvariantCulture, "{0,-6}  {1,3}  {2,5}  {3,5}  {4}", utc, db, t, hz, msg);

        ToggleButton SegLink(string s, string tip)
        {
            var b = new ToggleButton { Content = s, VerticalAlignment = VerticalAlignment.Center };
            b.Classes.Add("seg");
            ToolTip.SetTip(b, tip);
            b.Click += (o, e) => b.IsChecked = false;
            return b;
        }

        void AddRow(Control c, int row, bool lineBelow)
        {
            var g = new DockPanel();
            if (lineBelow) { var l = HLine(); DockPanel.SetDock(l, Dock.Bottom); g.Children.Add(l); }
            else { var l = HLine(); DockPanel.SetDock(l, Dock.Top); g.Children.Add(l); }
            g.Children.Add(c);
            Grid.SetRow(g, row);
            root.Children.Add(g);
        }

        // la stessa disposizione A si stringe sugli schermi piccoli: pannello dei messaggi piu' stretto, display e fascia piu' bassi
        void Relayout()
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            qsoCol.Width = new GridLength(w >= 1300 ? 520 : w >= 1100 ? 440 : 380);
            pingRow.Height = new GridLength(h >= 760 ? 236 : h >= 680 ? 200 : 160);
            dayRow.Height = new GridLength(h >= 760 ? 118 : h >= 680 ? 100 : 84);
            double fs = w >= 1200 ? 13 : 12;
            FontSize = fs;
            lblFreq.FontSize = w >= 1200 ? 22 : 18;
            lblClock.FontSize = w >= 1200 ? 18 : 15;
        }

        // ------------------------------------------------------------------ banda, modo, frequenza
        string PeriodKey() => "periodo_" + bandMhz + "_" + mode;

        double FreqFor(int mhz, MsMode m)
        {
            double f = set.GetD(Bands.Key(mhz, m), 0);
            if (f > 0) return f;
            return Bands.DefaultFreq(mhz, m, set.GetB("italia", true));
        }

        void ApplyBandMode(bool save)
        {
            foreach (var kv in bandBtns) kv.Value.IsChecked = kv.Key == bandMhz;
            foreach (var kv in modeBtns) kv.Value.IsChecked = kv.Key == mode;
            double f = FreqFor(bandMhz, mode);
            lblFreq.Text = f > 0 ? f.ToString("F3", CultureInfo.InvariantCulture) : bandMhz + " MHz";
            rx.PeriodSec = (int)set.GetD(PeriodKey(), Bands.DefaultPeriod(bandMhz, mode));
            rx.Mode = mode;
            ApplyPeriod();
            ApplyDecoderOptions();
            lblTxPer.Text = "TX " + txFirst + "°";
            MakeTxMessages();
            if (save) { set.Set("banda", bandMhz); set.Set("modo", mode.ToString()); SaveSettings(); }
            YAMS.PathModel.FreqMHz = bandMhz;
        }

        void ApplyPeriod()
        {
            lblPeriod.Text = rx.PeriodSec + " s";
            ping.PeriodSec = rx.PeriodSec;
            ping.Clear();
        }

        void ApplyDecoderOptions()
        {
            var o = rx.Options;
            o.MyCall = set.Get("mio_nominativo", "").ToUpperInvariant();
            o.MyGrid = MyGrid();
            o.HisCall = (txtDxCall?.Text ?? "").Trim().ToUpperInvariant();
            o.HisGrid = (txtDxGrid?.Text ?? "").Trim().ToUpperInvariant();
            o.RxFreq = set.GetD("rx_hz", 1500);
            o.DfTolerance = (int)set.GetD("df_tolleranza", 400);
            o.MinSigDb = (int)set.GetD("soglia_db", 1);
            o.IscatSubmode = set.Get("iscat", bandMhz <= 70 ? "A" : "B") == "B" ? 'B' : 'A';
            if (iscatForzato != '\0') o.IscatSubmode = iscatForzato;
            o.MskZap = chkZap?.IsChecked == true;
            o.Zap = chkZap?.IsChecked == true;
            o.MskNoiseBlanker = chkNb2?.IsChecked == true ? 1 : 0;   // NB2: in MSK144 anche il blanker a impulsi del decoder MSHV
            ping.MarkHz = o.RxFreq;
        }

        async Task EditFreq()
        {
            var tb = new TextBox { Text = lblFreq.Text, Width = 140 };
            var w = SmallDialog("Frequenza (MHz) per " + bandMhz + " MHz in " + mode, tb, out var ok);
            await w.ShowDialog(this);
            if (!ok()) return;
            if (double.TryParse(tb.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double f) && f > 1)
            {
                set.Set(Bands.Key(bandMhz, mode), f);
                ApplyBandMode(true);
            }
        }

        Window SmallDialog(string title, Control body, out Func<bool> ok)
        {
            bool res = false;
            var w = new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = PingTheme.B(PingTheme.Panel), Foreground = PingTheme.B(PingTheme.Fore) };
            foreach (var kv in Resources) w.Resources[kv.Key] = kv.Value;
            w.Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/PingStyles.axaml") });
            var bOk = Btn("OK", null, true); var bNo = Btn("Annulla");
            bOk.Click += (s, e) => { res = true; w.Close(); };
            bNo.Click += (s, e) => w.Close();
            var p = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
            p.Children.Add(T(title)); p.Children.Add(body);
            var r = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            r.Children.Add(bOk); r.Children.Add(bNo); p.Children.Add(r);
            w.Content = p;
            ok = () => res;
            return w;
        }

        // ------------------------------------------------------------------ messaggi del QSO (solo testo: niente trasmissione)
        void MakeTxMessages()
        {
            string me = set.Get("mio_nominativo", "").ToUpperInvariant(); if (me == "") me = "MIO";
            string dx = (txtDxCall?.Text ?? "").Trim().ToUpperInvariant(); if (dx == "") dx = "DX";
            string g4 = MyGrid(); g4 = g4.Length >= 4 ? g4.Substring(0, 4) : "JN70";
            string[] m;
            if (mode == MsMode.MSK144)
                m = new[] { $"{dx} {me} {g4}", $"{dx} {me} +02", $"{dx} {me} R+02", $"{dx} {me} RR73", $"{dx} {me} 73", $"CQ {me} {g4}" };
            else   // procedura IARU per FSK441, JTMS, ISCAT e JT6M
                m = new[] { $"{dx} {me} {g4}", $"{dx} {me} 26", $"{dx} {me} R26", $"RRRR {me}", $"73 {me}", $"CQ {me} {g4}" };
            for (int i = 0; i < 6; i++) txMsg[i].Text = m[i];
            steps[3].Content = mode == MsMode.MSK144 ? "RR73" : "RRR";
        }

        void SelectStep(int k)
        {
            for (int i = 0; i < 5; i++) steps[i].IsChecked = i == k;
            curStep = k;
            UpdateQsoLines();
        }

        // messaggio del passo scelto: azzurro «prossimo» in ricezione; in trasmissione rosso «in onda» e il seguente azzurro «poi»
        void UpdateQsoLines()
        {
            for (int i = 0; i < 6; i++)
            {
                var c = PingTheme.Fore; string note = ""; bool bold = false;
                if (i == curStep) { c = txNow ? PingTheme.Red : PingTheme.West; note = txNow ? "in onda" : (txEnabled ? "prossimo" : ""); bold = true; }
                else if (txNow && i == curStep + 1 && curStep < 4) { c = PingTheme.West; note = "poi"; bold = true; }
                txMsg[i].Foreground = PingTheme.B(c); txMsg[i].FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal;
                txNote[i].Text = note; txNote[i].Foreground = PingTheme.B(c);
            }
        }

        // ------------------------------------------------------------------ tratta e previsione (calcoli di YA-MS)
        string MyGrid()
        {
            string g = set.Get("mio_locatore", "");
            if (g == "") try { g = new Config(Path.Combine(dataDir, "config.ini")).Get("mio_locator", ""); } catch { }
            return g.Trim().ToUpperInvariant();
        }

        void LoadPathSettings()
        {
            txtDxCall.Text = set.Get("dx_nominativo", "");
            txtDxGrid.Text = set.Get("dx_locatore", "");
            // opzioni del calcolo condivise con la finestra di YA-MS (data/config.ini)
            try
            {
                var c = new Config(Path.Combine(dataDir, "config.ini"));
                PathModel.BetaFactor = c.GetB("angolo_beta", true);
                PathModel.BetaMaxElevDeg = c.GetD("angolo_beta_fino_a", 20);
                PathModel.HotSpotAuto = c.GetB("hot_spot_auto", true);
                PathModel.HotSpotOffsetKm = c.GetD("hot_spot_km", 150);
                PathModel.TrailLength = c.GetB("lunghezza_scie", false);
                PathModel.GrazingDuration = c.GetB("durata_radente", false);
                PathModel.BelowHorizon = c.GetB("radiante_sotto_orizzonte", false);
                MsGeometry.RadarHeightKm = c.GetD("quota_scie_km", 90);
            }
            catch { }
        }

        void OnDxChanged()
        {
            string call = (txtDxCall.Text ?? "").Trim().ToUpperInvariant(), grid = (txtDxGrid.Text ?? "").Trim().ToUpperInvariant();
            txtDxCall.Text = call; txtDxGrid.Text = grid;
            if (grid == "" && call != "")
            {
                try { var c = CallDb.Lookup(call); if (!string.IsNullOrEmpty(c)) { txtDxGrid.Text = grid = c; } } catch { }
            }
            if (call == set.Get("dx_nominativo", "") && grid == set.Get("dx_locatore", "")) return;
            set.Set("dx_nominativo", call); set.Set("dx_locatore", grid);
            ApplyDecoderOptions();
            MakeTxMessages();
            RecalcForecast();
        }

        void TakeDx(DecodeRow r)
        {
            string me = set.Get("mio_nominativo", "").ToUpperInvariant();
            string[] w = r.Msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string call = null, grid = null;
            foreach (string x in w)
            {
                string y = x.Trim('<', '>');
                if (y == me || y == "CQ" || y == "QRZ" || y == "DE") continue;
                if (call == null && LooksLikeCall(y)) call = y;
                else if (grid == null && y.Length == 4 && char.IsLetter(y[0]) && char.IsLetter(y[1]) && char.IsDigit(y[2]) && char.IsDigit(y[3]) && y != "RR73") grid = y;
            }
            if (call == null) return;
            txtDxCall.Text = call;
            txtDxGrid.Text = grid ?? (set.Get("dx_nominativo", "") == call ? set.Get("dx_locatore", "") : "");
            OnDxChanged();
        }

        static bool LooksLikeCall(string s)
        {
            if (s.Length < 3 || s.Length > 11) return false;
            bool dig = false, let = false;
            foreach (char c in s) { if (char.IsDigit(c)) dig = true; else if (char.IsLetter(c)) let = true; else if (c != '/') return false; }
            return dig && let && !(s.Length == 4 && char.IsLetter(s[0]) && char.IsLetter(s[1]) && char.IsDigit(s[2]) && char.IsDigit(s[3]));
        }

        void RecalcForecast()
        {
            string g1 = MyGrid(), g2 = (txtDxGrid.Text ?? "").Trim().ToUpperInvariant();
            if (!Astro.TryLocator(g1, out LatLon home) || !Astro.TryLocator(g2, out LatLon dx))
            {
                forecast = null; ShowForecast(); return;
            }
            if (forecastRunning) return;
            if (rx.Busy) { DispatcherTimer.RunOnce(RecalcForecast, TimeSpan.FromSeconds(2)); return; }   // mai durante una decodifica
            forecastRunning = true;
            var th = new System.Threading.Thread(() =>
            {
                PathForecast f = null;
                try { f = PathForecast.Compute(home, dx, DateTime.UtcNow, dataDir); } catch (Exception ex) { f = new PathForecast { Message = ex.Message }; }
                Dispatcher.UIThread.Post(() => { forecastRunning = false; forecast = f; ShowForecast(); });
            })
            { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "previsione" };
            th.Start();
        }

        void ShowForecast()
        {
            var f = forecast;
            bar24.Forecast = f;
            bar24.InvalidateVisual();
            if (f == null || !f.Valid)
            {
                lblDist.Text = ""; lblDirect.Text = ""; lblHotA.Text = f?.Message ?? ""; lblHotB.Text = ""; lblDxPoints.Text = ""; lblShower.Text = "";
                return;
            }
            lblDist.Text = f.DistKm.ToString("F0") + " km";
            lblDirect.Text = "diretta " + f.BearingDirect.ToString("F0") + "°";
            int pa = (int)Math.Round(f.ShareA * 100), pb = 100 - pa;
            lblHotA.Text = "HOT " + f.HotAName + " " + f.HotABearing.ToString("F0") + "°" + (f.RecommendA ? " consigliato, " + pa + "%" : "");
            lblHotB.Text = "HOT " + f.HotBName + " " + f.HotBBearing.ToString("F0") + "°" + (!f.RecommendA ? " consigliato, " + pb + "%" : "");
            lblDxPoints.Text = "il DX punti a " + (f.RecommendA ? f.HotADxBearing : f.HotBDxBearing).ToString("F0") + "°";
            if (f.Showers.Count > 0)
            {
                var s = f.Showers[0];
                lblShower.Text = s.Name + ": radiante " + s.Az.ToString("F0") + "°, alto " + s.El.ToString("F0") + "°";
            }
            else lblShower.Text = "nessuno sciame attivo: solo sporadiche";
            // suggerimento: quando conviene girare l'antenna sull'altro lato
            bar24.Hint = "";
            int nowIdx = (int)Math.Floor((DateTime.UtcNow - f.From).TotalHours);
            if (nowIdx >= 0 && nowIdx < 24)
            {
                bool a = f.HourA[nowIdx] >= f.HourB[nowIdx];
                for (int i = nowIdx + 1; i < 24; i++)
                    if ((f.HourA[i] >= f.HourB[i]) != a && f.HourA[i] + f.HourB[i] > 0)
                    {
                        bar24.Hint = "Gira l'antenna verso " + (a ? f.HotBName : f.HotAName) + " dalle " + f.From.AddHours(i).ToString("HH:mm");
                        break;
                    }
            }
            bar24.InvalidateVisual();
        }

        void OpenPathWindow()
        {
            try
            {
                var w = YAMS.MainWindow.Current;
                if (w == null || !w.IsVisible) { w = new YAMS.MainWindow(); w.Closed += (s, e) => { LoadPathSettings(); RecalcForecast(); }; w.Show(); }
                else w.Activate();
            }
            catch (Exception ex) { lblStatus.Text = "Tratta e sciami: " + ex.Message; }
        }

        // ------------------------------------------------------------------ audio, WAV, decodifiche
        void StartAudio()
        {
            audio?.Stop();
            wavMode = false;
            audio = AudioInput.Create();
            audio.Samples += x => rx.Feed(x);
            string dev = set.Get("audio_ingresso", "predefinito");
            if (!audio.Start(dev)) lblStatus.Text = "Audio: " + (audio.Error ?? "non disponibile") + ". Scegli l'ingresso in Opzioni > Radio e audio.";
            else lblStatus.Text = "In ascolto: " + dev;
            ping.Caption = "";
        }

        async Task OpenWav()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Apri un WAV", AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("WAV") { Patterns = new[] { "*.wav", "*.WAV" } } }
            });
            if (files == null || files.Count == 0) return;
            string p = files[0].TryGetLocalPath();
            if (p != null) DecodeWav(p);
        }

        char iscatForzato; // solo da riga di comando (--modo ISCAT-A / ISCAT-B)
        public void SetMode(string m)
        {
            string u = m.ToUpperInvariant(); iscatForzato = u == "ISCAT-A" ? 'A' : u == "ISCAT-B" ? 'B' : '\0';
            if (u.StartsWith("ISCAT")) m = "ISCAT";
            if (Enum.TryParse(m, true, out MsMode md)) { mode = md; ApplyBandMode(false); }
        }

        public void DecodeWav(string path)
        {
            try
            {
                audio?.Stop();
                wavMode = true;
                short[] s = Wav.Read(path, out int rate);
                short[] orig = rate == 11025 && !rx.Zap && !rx.Nb2 ? s : null; // WAV a 11025 Hz: ai decoder JT6M/ISCAT/FSK441/JTMS va l'originale
                if (rate == 11025)
                {
                    // 11025 -> 12000 Hz per il display e per i decoder (lineare: basta per lo spettro; i decoder a 11025 Hz tornano indietro)
                    int n = (int)((long)s.Length * 12000 / 11025); var y = new short[n];
                    for (int i = 0; i < n; i++) { double t = i * 11025.0 / 12000.0; int k = (int)t; double a = t - k; y[i] = (short)(k + 1 < s.Length ? s[k] * (1 - a) + s[k + 1] * a : s[Math.Min(k, s.Length - 1)]); }
                    s = y;
                }
                if (rx.Zap || rx.Nb2) s = MsCleaner.ProcessOnce(s, rx.Zap, rx.Nb2);
                int per = s.Length > 16 * 12000 ? 30 : 15;
                if (per != rx.PeriodSec) { rx.PeriodSec = per; lblPeriod.Text = per + " s"; ping.PeriodSec = per; }
                ping.Clear();
                var cols = rx.SpectrumOf(s);
                ping.SetFloor(cols);
                foreach (var c in cols) ping.AddColumn(c);
                ping.Caption = Path.GetFileName(path);
                ping.Flush();
                string name = Path.GetFileNameWithoutExtension(path);
                DateTime t0 = DateTime.UtcNow.Date;
                // ora dal nome (aammgg_hhmmss) se c'e'
                var mt = System.Text.RegularExpressions.Regex.Match(name, @"(\d{6})_(\d{4,6})");
                if (mt.Success) { string hh = mt.Groups[2].Value.PadRight(6, '0'); DateTime.TryParseExact(hh, "HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t0); }
                lblStatus.Text = "Decodifica di " + Path.GetFileName(path) + " in " + mode + "...";
                rx.StartDecode(t0, s, mode, false, orig);
            }
            catch (Exception ex) { lblStatus.Text = "WAV: " + ex.Message; }
        }

        void OnDecoded(DateTime start, MsMode m, List<MsDecode> list, double ms)
        {
            string me = set.Get("mio_nominativo", "");
            int n = 0;
            foreach (var d in list)
            {
                var r = DecodeRow.From(m, d, me);
                if (string.IsNullOrWhiteSpace(r.Msg)) continue;
                if (r.Utc != null && r.Utc.Length == 6) r.Utc = r.Utc;   // hhmmss come MSHV
                string dxc = (txtDxCall.Text ?? "").Trim().ToUpperInvariant();
                var fc = forecast;
                if (dxc.Length >= 3 && fc != null && fc.Valid && (" " + r.Msg.Replace("<", "").Replace(">", "") + " ").Contains(" " + dxc + " "))
                {
                    DateTime when = (wavMode ? DateTime.UtcNow : start).AddSeconds(wavMode ? 0 : r.TSec);
                    int hi = (int)Math.Floor((when - fc.From).TotalHours);
                    if (hi >= 0 && hi < 24) { r.Side = fc.HourA[hi] >= fc.HourB[hi] ? "A" : "B"; bar24.Pings.Add((when, r.Side == "A")); }
                }
                decodes.Add(r); n++;
                if (start == shownPeriod || wavMode)
                {
                    string w = r.Width;
                    double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double wd);
                    if (m == MsMode.FSK441 || m == MsMode.JTMS || m == MsMode.MSK144) wd /= 1000.0;   // ms
                    ping.AddLabel(r.TSec, (r.Db.StartsWith("-") ? r.Db : "+" + r.Db) + " dB" + (wd > 0 ? ", " + wd.ToString("0.0", CultureInfo.CurrentCulture) + " s" : ""));
                }
            }
            while (decodes.Count > 500) decodes.RemoveAt(0);
            bar24.Pings.RemoveAll(p => (DateTime.UtcNow - p.t).TotalHours > 24);
            bar24.InvalidateVisual();
            if (n > 0) decList.ScrollIntoView(decodes[decodes.Count - 1]);
            lblStatus.Text = m + " " + start.ToString("HH:mm:ss") + ": " + n + " righe in " + ms.ToString("F0") + " ms";
            int pings = decodes.Count(d => d.ToMe);
            lblQsoInfo.Text = pings > 0 ? "Righe rivolte a me: " + pings + "." : "";
        }

        void Tick()
        {
            DateTime now = DateTime.UtcNow;
            lblClock.Text = now.ToString("HH:mm:ss");
            if (!wavMode)
            {
                DateTime ps = rx.PeriodOf(now);
                if (ps != shownPeriod) { shownPeriod = ps; ping.Clear(); }
                List<SpecColumn> cols;
                lock (pendingCols) { cols = new List<SpecColumn>(pendingCols); pendingCols.Clear(); }
                foreach (var c in cols) ping.AddColumn(c);
                if (cols.Count > 0) ping.Flush();
                lblLevel.Text = audio != null && audio.Error == null ? "audio " + rx.Level.ToString("F0") + " dB" : "";
            }
            else lock (pendingCols) pendingCols.Clear();
            UpdatePeriodState(now);
            // previsione ogni 5 minuti: mai durante una decodifica; con la trasmissione accesa, nei periodi TX (decoder fermo)
            if (forecast != null && (now - forecast.Computed).TotalMinutes >= 5 && (!txEnabled || txNow)) RecalcForecast();
        }

        // ------------------------------------------------------------------ periodo in corso: ricezione o trasmissione (bozzetto RX/TX)
        void UpdatePeriodState(DateTime now)
        {
            int per = Math.Max(1, rx.PeriodSec);
            int sec = (int)now.TimeOfDay.TotalSeconds;
            int idx = (sec / per) % 2 + 1;                 // 1° o 2° periodo, come MSHV
            int left = per - sec % per;
            DateTime pStart = now.Date.AddSeconds(sec - sec % per);
            // in questa versione non si trasmette mai: lo stato TX si vede solo con --prova-tx (nessun audio, nessun PTT)
            if (Program.PingTxProva && (now - openedAt).TotalSeconds > 2.5 && !rx.Busy) { txEnabled = true; idx = txFirst; }
            bool tx = txEnabled && idx == txFirst;
            perFill.Width = 18.0 * (per - left) / per;
            perFill.Background = PingTheme.B(tx ? PingTheme.Red : PingTheme.Ok);
            lblPerState.Text = (tx ? "TX " : "RX ") + idx + "° " + left + "s";
            lblPerState.Foreground = PingTheme.B(tx ? PingTheme.Red : PingTheme.Ok);
            if (tx != txNow)
            {
                txNow = tx;
                lblFreq.Foreground = PingTheme.B(tx ? PingTheme.Red : PingTheme.Fore);
                toolsPanel.Opacity = tx ? 0.35 : 1;
                if (tx) bStop.Classes.Add("stop"); else bStop.Classes.Remove("stop");
                ToolTip.SetTip(bStop, tx ? "Ferma la trasmissione subito" : "Ferma la decodifica in corso e svuota l'elenco");
                bTx.Content = txEnabled ? "TX abilitato" : "Abilita TX";
                bar24.TxNow = tx;
                if (!tx) { ping.TxMsg = null; MarkOnAir(null); }
                UpdateQsoLines();
                bar24.InvalidateVisual();
            }
            if (tx)
            {
                string msg = txMsg[Math.Min(curStep, 5)].Text;
                if (pStart != lastTxPeriod || Program.PingTxProva && lastTxPeriod == DateTime.MinValue)
                {
                    lastTxPeriod = pStart;
                    var row = new DecodeRow { IsTx = true, OnAir = true, Utc = pStart.ToString("HH:mm:ss"), Msg = msg };
                    MarkOnAir(row);
                    bar24.TxPeriods.Add(pStart); bar24.TxPeriods.RemoveAll(p => (now - p).TotalHours > 24);
                    bar24.InvalidateVisual();
                }
                ping.TxMsg = msg;
                ping.TxInfo = "ancora " + left + " s, poi ricezione" + (shownPeriod != DateTime.MinValue && !wavMode ? " · display del periodo " + shownPeriod.ToString("HH:mm:ss") : "");
                ping.InvalidateVisual();
            }
            UpdateYamsStatus(now, tx);
        }

        // la riga «in onda» e' una sola: le altre righe TX tornano normali
        void MarkOnAir(DecodeRow add)
        {
            for (int i = 0; i < decodes.Count; i++)
                if (decodes[i].IsTx && decodes[i].OnAir)
                {
                    var o = decodes[i];
                    decodes[i] = new DecodeRow { IsTx = true, OnAir = false, Utc = o.Utc, Msg = o.Msg };
                }
            if (add != null) { decodes.Add(add); decList.ScrollIntoView(add); }
        }

        void UpdateYamsStatus(DateTime now, bool tx)
        {
            var f = forecast;
            string calc;
            if (forecastRunning) calc = "YA-MS: calcolo in corso" + (tx ? " (periodo TX, decoder fermo)" : "");
            else if (f == null || !f.Valid) calc = "YA-MS: nessuna previsione (servono i due locatori)";
            else
            {
                DateTime next = f.Computed.AddMinutes(5);
                calc = "YA-MS: ultimo calcolo " + f.Computed.ToString("HH:mm:ss") + ", il prossimo " + (txEnabled ? "nel primo periodo TX dopo le " + next.ToString("HH:mm") : "alle " + next.ToString("HH:mm") + ", mai durante una decodifica");
            }
            string text = calc + " · rotore: " + (tx ? "fermo in trasmissione" : "non collegato");
            if (lblYams.Text != text) lblYams.Text = text;
        }

        // ------------------------------------------------------------------ opzioni
        async Task OpenOptions()
        {
            var w = new OptionsWindow(set, Resources);
            await w.ShowDialog(this);
            if (w.Changed)
            {
                SaveSettings();
                bool light = set.GetB("tema_chiaro", false);
                if (light != PingTheme.Light) { RestartWindow(); return; }
                ApplyBandMode(false);
                if (w.AudioChanged && !wavMode) StartAudio();
                RecalcForecast();
            }
        }

        void RestartWindow()
        {
            SaveSettings();
            var nw = new PingWindow { Position = Position, Width = Width, Height = Height, WindowStartupLocation = WindowStartupLocation.Manual };
            if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime d) d.MainWindow = nw;
            audio?.Stop(); timer.Stop();
            nw.Show();
            replacing = true;
            Close();
        }
        bool replacing;

        void SaveSettings()
        {
            try
            {
                set.Set("tx_periodo", txFirst);
                set.Save();
            }
            catch { }
        }

        // ------------------------------------------------------------------ foto per le prove (anche in CI)
        public async Task SaveShot(string file)
        {
            await Task.Delay(300);
            var px = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using var bmp = new RenderTargetBitmap(px, new Vector(96, 96));
            bmp.Render(this);
            bmp.Save(file);
        }
    }
}
