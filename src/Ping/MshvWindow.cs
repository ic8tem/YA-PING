// YA-PING - finestra unica: all'avvio la Vista MSHV (disegno MSHV di NBMODES 1.5.0 con le correzioni della 1.10.0, voce 335),
// solo meteor scatter; le pillole «MSHV | YA-MS» della fascia mostrano nella stessa finestra la grafica completa di YA-MS.
// Bozzetti approvati da IC8TEM: 16/12/2026 (bozzetto-vista-mshv-pillole.html) e 24/12/2026 (versione «A rifinita»:
// una riga di comandi sotto il display, linee sottili al posto dei riquadri, margini di 8 pixel).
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
using YAPING.Seq;

namespace YAPING
{
    public enum RowKind { Normal, Cq, ToMe, Tx, Header }

    /// <summary>Riga delle decodifiche (colonne di MSHV) e il suo colore nella Vista MSHV.</summary>
    public sealed class DecodeRow
    {
        public string Utc = "", Db = "", T = "", Hz = "", Msg = "", Width = "";
        public bool ToMe;
        public double TSec;
        public RowKind Kind;
        public string Line = "";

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
                r.ToMe = (" " + r.Msg.Replace("<", "").Replace(">", "") + " ").Contains(" " + myCall.Trim().ToUpperInvariant() + " ");
            r.Kind = r.ToMe ? RowKind.ToMe : r.Msg.StartsWith("CQ ") ? RowKind.Cq : RowKind.Normal;
            r.Line = string.Format(CultureInfo.InvariantCulture, "{0,-6} {1,3} {2,5} {3,5} & {4}", r.Utc, r.Db, r.T, r.Hz, r.Msg);
            return r;
        }
    }

    public sealed class MshvWindow : Window
    {
        public static MshvWindow Current;
        readonly Config set;               // data/ya-ping.ini
        readonly string dataDir;
        readonly RxEngine rx = new RxEngine();
        AudioInput audio;
        int bandMhz = 144;
        MsMode mode = MsMode.MSK144;
        int txFirst = 1, curStep;
        bool wavMode, txEnabled, txNow, tuning;
        Rig rig; readonly TxEngine tx = new TxEngine();
        DateTime lastUserAction = DateTime.UtcNow;
        string lastRcvdReport = "";
        Button bTxEnable, bStopTx, bTune, bLogQso, bCq;
        ToggleButton tglWatchdog, tglAutoSeq;
        Slider sldTxLevel;
        DateTime lastTxPeriod = DateTime.MinValue, lastHeader = DateTime.MinValue;
        readonly DateTime openedAt = DateTime.UtcNow;
        readonly List<SpecColumn> pendingCols = new List<SpecColumn>();
        DispatcherTimer timer;
        char iscatForzato;

        // fascia
        ComboBox cmbBand, cmbMode;
        TextBlock lblFreq, lblClock, lblTrx, lblTxPer, lblAudio;
        Border trxBox, trxFill, frame;
        StackPanel rxInfo;   // livello S e audio, a destra nella fascia: in trasmissione lasciano il posto a «Ferma TX»
        ToggleButton pillMshv, pillYams;
        Button bStopTxTop;
        // vista MSHV
        Grid body, mshvView;
        ContentControl yamsHost;
        RowDefinition dispRow;
        MsPanel cur, prev;
        TextBlock lblCur, lblPrev, lblStatus;
        Frase titCur = new Frase("Periodo corrente"), titPrev = new Frase("Periodo precedente");
        NumericUpDown numStart, numBand, numFtol, numRx;
        Slider sldWhite, sldTone, sldContrast;
        Button bWhite;
        CheckBox chkZap, chkNb2, chkTx1, chkSwl, chkSh;
        ToggleButton tglDecAll, tglReal;
        TextBox txtDxCall, txtDxGrid, txtReport;
        TextBlock lblModeBox, lblDxInfo;
        ComboBox cmbTr;
        readonly ToggleButton[] aimButtons = new ToggleButton[3];   // Diretta, HOT A, HOT B
        HotSpots hot; Aim aim = Aim.None; string aimKey = "";
        readonly Border[] sCells = new Border[10];
        Border levelFill;
        Button bMonitor;
        readonly ObservableCollection<DecodeRow> rowsAll = new ObservableCollection<DecodeRow>(), rowsRx = new ObservableCollection<DecodeRow>();
        ListBox lstAll, lstRx;
        readonly TextBox[] txBoxes = new TextBox[6];
        readonly Button[] txButtons = new Button[6];
        // YA-MS nella stessa finestra
        YAMS.MainWindow yams;
        int newWhileYams; bool toMeWhileYams;

        static readonly IBrush BgBrush = new SolidColorBrush(Color.Parse("#1B2030"));
        static readonly IBrush BarBrush = new SolidColorBrush(Color.Parse("#151A27"));
        static readonly IBrush EdgeBrush = new SolidColorBrush(Color.Parse("#3A4560"));
        static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#9AA6C0"));
        static readonly IBrush ForeBrush = new SolidColorBrush(Color.Parse("#E8ECF5"));
        static readonly IBrush BoxBrush = new SolidColorBrush(Color.Parse("#0B0E16"));
        static readonly IBrush RxBrush = new SolidColorBrush(Color.Parse("#14532D"));
        static readonly IBrush TxBrush = new SolidColorBrush(Color.Parse("#D32F2F"));
        static readonly IBrush LineBrush = new SolidColorBrush(Color.Parse("#2A3247"));      // linee fra le zone
        static readonly IBrush RxFill = new SolidColorBrush(Color.Parse("#1F8A3C")), TxBack = new SolidColorBrush(Color.Parse("#7F1D1D"));
        const double TrxWidth = 104;
        const string Mono = "Courier New, DejaVu Sans Mono, Consolas, Menlo, monospace";

        public MshvWindow()
        {
            Current = this;
            dataDir = AppPaths.DataDir;
            set = new Config(Path.Combine(dataDir, "ya-ping.ini"));
            PingTheme.Set(false);   // colori delle Opzioni
            ApplyResources();
            Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/PingStyles.axaml") });
            Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/MshvStyles.axaml") });
            Tr(() => Title = "YA-PING " + AppPaths.Version + " - meteor scatter - " + Lang.T("a cura di Costantino IC8TEM"));
            try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://YA-PING/src/Assets/ya-ping.png"))); } catch { }
            Width = Math.Max(1000, set.GetD("larghezza", 1366)); Height = Math.Max(700, set.GetD("altezza", 768));
            MinWidth = 900; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontSize = 13; FontFamily = new FontFamily(PingTheme.Font);
            Background = BgBrush; Foreground = ForeBrush;

            bandMhz = (int)set.GetD("banda", 144);
            if (Array.IndexOf(Bands.Mhz, bandMhz) < 0) bandMhz = 144;
            Enum.TryParse(set.Get("modo", "MSK144"), out mode);
            txFirst = (int)set.GetD("tx_periodo", 1);

            Build();
            ApplyBandMode(false);
            LoadDx();

            rx.Zap = chkZap.IsChecked == true; rx.Nb2 = chkNb2.IsChecked == true;
            rx.Column += c => { lock (pendingCols) pendingCols.Add(c); };
            rx.PeriodDone += (start, s) => Dispatcher.UIThread.Post(() => { if (cur.Start == start) cur.Samples = s; else if (prev.Start == start) prev.Samples = s; });
            rx.Decoded += (start, m, list, ms, pick) => Dispatcher.UIThread.Post(() => OnDecoded(start, m, list, ms, pick));
            rx.DecodedRealtime += (start, list) => Dispatcher.UIThread.Post(() => OnDecoded(start, MsMode.MSK144, list, 0, false, true));
            rx.Status += s => Dispatcher.UIThread.Post(() => StatoTesto(s));

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => Tick();
            timer.Start();

            Opened += (s, e) =>
            {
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
                ApplyTxSettings();
                tx.Status += s => Dispatcher.UIThread.Post(() => { StatoTesto(s); UpdateTxButtons(); });
                if (Program.TxWav != null)
                {
                    rig = new Rig { Ptt = PttMode.Vox }; tx.Rig = rig; tx.WavOut = Program.TxWav;
                    wavMode = false; txEnabled = true; lastTxPeriod = DateTime.MinValue; UpdateTxButtons();
                }
                else if (NeedRig() && !Program.PingTxProva) EnsureRig();
                if (string.IsNullOrWhiteSpace(set.Get("mio_nominativo", "")) || string.IsNullOrWhiteSpace(MyGrid()))
                    Stato("Scrivi nominativo e locatore in ☰ > Opzioni > Stazione");
                if (set.Get("vista", "mshv") == "yams" && Program.PingShot == null) ShowYams();
            };
            Closing += (s, e) =>
            {
                timer.Stop();
                try { tx.Stop(); } catch { }
                try { rig?.Close(); } catch { }
                audio?.Stop();
                if (WindowState == WindowState.Normal) { set.Set("larghezza", Width); set.Set("altezza", Height); }
                SaveSettings();
                try { yams?.ShutdownEmbedded(); } catch { }
            };
            SizeChanged += (s, e) => Relayout();
            KeyDown += (s, e) => { if (e.Key == Key.F2) { if (yamsHost.IsVisible) ShowMshv(); else ShowYams(); e.Handled = true; } };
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
        }

        // ------------------------------------------------------------------ lingua
        // Ogni testo fisso della finestra si scrive con Tr(): resta nell'elenco e si riscrive quando la lingua cambia
        // (la lingua si sceglie nella grafica di YA-MS). I messaggi di stato si tengono come Frase (chiave e valori).
        readonly List<Action> testi = new List<Action>();
        string linguaMostrata = Lang.Code;
        object stato = "";   // ultimo messaggio di stato: Frase, oppure testo già pronto

        void Tr(Action scrivi) { scrivi(); testi.Add(scrivi); }
        void Tip(Control c, string chiave) { if (chiave != null) Tr(() => ToolTip.SetTip(c, Lang.T(chiave))); }
        void Stato(string chiave, params object[] valori) => StatoTesto(new Frase(chiave, valori));
        void StatoTesto(object s) { stato = s ?? ""; lblStatus.Text = stato.ToString(); }

        /// <summary>Lingua cambiata: si riscrivono i testi, senza ricostruire la finestra (QSO, decodifiche e trasmissione restano com'erano).</summary>
        void CambiaLingua()
        {
            if (linguaMostrata == Lang.Code) return;
            linguaMostrata = Lang.Code;
            foreach (var a in testi) a();
            lblStatus.Text = stato.ToString();
            ShowDxInfo(); UpdatePills(); UpdateTxButtons(); SetTxFirst(txFirst); ApplyWhite();   // scritte che cambiano con i valori
            UpdateLevel(audio != null && audio.Error == null && !wavMode ? rx.Level : 0);
        }

        // ------------------------------------------------------------------ piccoli costruttori
        /// <summary>Etichetta fissa: il testo italiano è la chiave della traduzione.</summary>
        TextBlock LT(string chiave, IBrush fg = null, double size = 0)
        {
            var t = T("", fg, size);
            Tr(() => t.Text = Lang.T(chiave));
            return t;
        }
        static TextBlock T(string s, IBrush fg = null, double size = 0, FontWeight w = FontWeight.Normal)
        {
            var t = new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center, FontWeight = w };
            if (fg != null) t.Foreground = fg;
            if (size > 0) t.FontSize = size;
            return t;
        }
        Button B(string s, string tip = null, bool enabled = true)
        {
            var b = new Button { IsEnabled = enabled };
            b.Classes.Add("m");
            Tr(() => b.Content = Lang.T(s)); Tip(b, tip);
            return b;
        }
        ToggleButton TB(string s, string tip = null)
        {
            var b = new ToggleButton();
            b.Classes.Add("m");
            Tr(() => b.Content = Lang.T(s)); Tip(b, tip);
            return b;
        }
        NumericUpDown Num(double min, double max, double val, double step, double width, string tip)
        {
            var n = new NumericUpDown { Minimum = (decimal)min, Maximum = (decimal)max, Value = (decimal)Math.Max(min, Math.Min(max, val)), Increment = (decimal)step, Width = width, FormatString = "0", ShowButtonSpinner = false, TextAlignment = TextAlignment.Right };
            n.Classes.Add("m");
            Tip(n, tip);
            return n;
        }
        CheckBox Chk(string s, bool on, string tip, bool enabled = true)
        {
            var c = new CheckBox { IsChecked = on, IsEnabled = enabled };
            c.Classes.Add("m");
            Tr(() => c.Content = Lang.T(s)); Tip(c, tip);
            return c;
        }
        static Border Box(Control c, IBrush bg = null) => new Border { Background = bg ?? BoxBrush, BorderBrush = EdgeBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(8, 1), Child = c, VerticalAlignment = VerticalAlignment.Center };
        static StackPanel Row(double spacing = 6) => new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
        static Border Sep() => new Border { Width = 1, Height = 18, Background = EdgeBrush, VerticalAlignment = VerticalAlignment.Center };
        const double LevelWidth = 88;
        const string Tappa2 = "Non ancora disponibile in questa versione.";

        static readonly (int mhz, string name)[] BandNames = { (28, "10 m"), (40, "8 m"), (50, "6 m"), (70, "4 m"), (144, "2 m"), (222, "1,25 m"), (432, "70 cm") };
        static string BandName(int mhz) { foreach (var b in BandNames) if (b.mhz == mhz) return b.name; return mhz + " MHz"; }

        // ------------------------------------------------------------------ costruzione
        void Build()
        {
            var root = new DockPanel();
            var fascia = BuildFascia();
            DockPanel.SetDock(fascia, Dock.Top);
            root.Children.Add(fascia);
            body = new Grid();
            mshvView = BuildMshv();
            yamsHost = new ContentControl { IsVisible = false, Background = Brushes.White };
            body.Children.Add(mshvView);
            body.Children.Add(yamsHost);
            root.Children.Add(body);
            frame = new Border { BorderThickness = new Thickness(1), BorderBrush = LineBrush, Child = root };   // rosso in trasmissione
            Content = frame;
        }

        Control BuildFascia()
        {
            var bar = new DockPanel { Background = BarBrush, Height = 40, LastChildFill = true };
            var left = Row(6); left.Margin = new Thickness(8, 0, 0, 0);
            var menu = B("☰ ▾", "Opzioni, file WAV, audio dal vivo");
            var mf = new MenuFlyout();
            MenuItem MI(string h, Action a) { var m = new MenuItem(); Tr(() => m.Header = Lang.T(h)); m.Click += (s, e) => a(); return m; }
            mf.Items.Add(MI("Opzioni…", async () => await OpenOptions()));
            mf.Items.Add(MI("Macro dei messaggi Tx…", async () => await OpenOptions("Macro")));
            mf.Items.Add(MI("Apri un WAV…", async () => await OpenWav()));
            mf.Items.Add(MI("Torna all'audio dal vivo", () => { wavMode = false; StartAudio(); }));
            mf.Items.Add(new Separator());
            mf.Items.Add(MI("Mostra la grafica di YA-MS (F2)", ShowYams));
            mf.Items.Add(MI("Esci", Close));
            menu.Flyout = mf;
            cmbBand = new ComboBox { ItemsSource = BandNames.Select(b => b.name).ToList(), Width = 84 };
            cmbBand.Classes.Add("m");
            Tip(cmbBand, "Banda (trasmissione spenta di serie su 40, 70 e 222 MHz)");
            cmbBand.SelectionChanged += (s, e) => { int i = cmbBand.SelectedIndex; if (i >= 0 && BandNames[i].mhz != bandMhz) { bandMhz = BandNames[i].mhz; ApplyBandMode(true); } };
            cmbMode = new ComboBox { ItemsSource = Bands.Modes.Select(m => m.ToString()).ToList(), Width = 98 };
            cmbMode.Classes.Add("m");
            cmbMode.SelectionChanged += (s, e) => { int i = cmbMode.SelectedIndex; if (i >= 0 && Bands.Modes[i] != mode) { mode = Bands.Modes[i]; iscatForzato = '\0'; ApplyBandMode(true); } };
            lblFreq = T("144,360 000", ForeBrush, 19, FontWeight.SemiBold); lblFreq.FontFamily = new FontFamily(Mono);
            var freqBox = Box(lblFreq); freqBox.Cursor = new Cursor(StandardCursorType.Hand);
            Tip(freqBox, "Frequenza di lavoro (clic per cambiarla); di serie quella del foglio europeo V3");
            freqBox.PointerPressed += async (s, e) => await EditFreq();
            lblClock = T("00:00:00", new SolidColorBrush(Color.Parse("#7DD3FC")), 19, FontWeight.SemiBold); lblClock.FontFamily = new FontFamily(Mono);
            lblTrx = T("RX", new SolidColorBrush(Color.Parse("#BBF7D0")), 13, FontWeight.Bold);
            lblTrx.HorizontalAlignment = HorizontalAlignment.Center;
            trxFill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = RxFill };
            trxBox = new Border { Background = RxBrush, CornerRadius = new CornerRadius(3), ClipToBounds = true, Width = TrxWidth, Height = 24, Child = new Grid { Children = { trxFill, lblTrx } }, VerticalAlignment = VerticalAlignment.Center };
            Tip(trxBox, "Periodo in corso: ricezione o trasmissione, primo o secondo, secondi che mancano");
            lblTxPer = T("");
            var txPerBtn = new Button { Content = lblTxPer }; txPerBtn.Classes.Add("m");
            Tip(txPerBtn, "Periodo in cui si trasmetterà: primo o secondo (clic per cambiarlo)");
            txPerBtn.Click += (s, e) => SetTxFirst(txFirst == 1 ? 2 : 1);
            pillMshv = new ToggleButton { Content = "MSHV", IsChecked = true }; pillMshv.Classes.Add("pill");
            pillYams = new ToggleButton { Content = "YA-MS" }; pillYams.Classes.Add("pill");
            Tip(pillMshv, "Vista MSHV: display meteor scatter, decodifiche e messaggi (F2 per passare)");
            Tip(pillYams, "Grafica di YA-MS nella stessa finestra: previsioni, sciami, radar, mappe (F2 per passare). La ricezione continua.");
            pillMshv.Click += (s, e) => ShowMshv();
            pillYams.Click += (s, e) => ShowYams();
            var pills = new Border { BorderBrush = EdgeBrush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(1), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { pillMshv, pillYams } }, VerticalAlignment = VerticalAlignment.Center };
            foreach (var c in new Control[] { menu, cmbBand, cmbMode, freqBox, Box(lblClock), trxBox, txPerBtn, pills }) left.Children.Add(c);
            var right = Row(8); right.Margin = new Thickness(0, 0, 8, 0);
            lblAudio = T("", MutedBrush, 12);
            bStopTxTop = B("Ferma TX", "Ferma la trasmissione subito"); bStopTxTop.Classes.Add("red"); bStopTxTop.IsVisible = false;
            bStopTxTop.Click += (s, e) => StopTx("Trasmissione fermata");
            var sm = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 10; i++) { sCells[i] = new Border { Width = 5, Height = 11, Background = EdgeBrush }; sm.Children.Add(sCells[i]); }
            Tip(sm, "Livello dell'audio in ingresso");
            rxInfo = Row(6);
            foreach (var c in new Control[] { T("S", MutedBrush, 12), sm, lblAudio }) rxInfo.Children.Add(c);
            right.Children.Add(bStopTxTop); right.Children.Add(rxInfo);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            bar.Children.Add(new ScrollViewer { Content = left, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            return new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(0, 0, 0, 1), Child = bar };
        }

        Grid BuildMshv()
        {
            var g = new Grid { RowDefinitions = new RowDefinitions("256,Auto,*,Auto,152") };
            // cursori sottili come nel bozzetto approvato; solo qui, la grafica di YA-MS tiene i suoi
            foreach (var k in new[] { "SliderHorizontalThumbWidth", "SliderHorizontalThumbHeight", "SliderVerticalThumbWidth", "SliderVerticalThumbHeight" }) g.Resources[k] = 12.0;
            g.Resources["SliderThumbCornerRadius"] = new CornerRadius(6);
            g.Resources["SliderPreContentMargin"] = g.Resources["SliderPostContentMargin"] = new GridLength(5);
            g.Resources["SliderHorizontalHeight"] = g.Resources["SliderVerticalWidth"] = 14.0;
            foreach (var k in new[] { "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed", "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed" }) g.Resources[k] = new SolidColorBrush(Color.Parse("#7DD3FC"));
            foreach (var k in new[] { "SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed" }) g.Resources[k] = EdgeBrush;
            dispRow = g.RowDefinitions[0];

            // ---- display meteor scatter: periodo corrente e precedente, a destra tono e contrasto
            var disp = new Grid { ColumnDefinitions = new ColumnDefinitions("*,88") };
            var panels = new Grid { RowDefinitions = new RowDefinitions("*,*") };
            cur = new MsPanel(); prev = new MsPanel();
            lblCur = T("", Brushes.White, 11); lblPrev = T("", Brushes.White, 11);
            Tr(() => { lblCur.Text = titCur.ToString(); lblPrev.Text = titPrev.ToString(); });
            Tip(cur, MsPanel.Aiuto); Tip(prev, MsPanel.Aiuto);
            Control Pan(TextBlock l, MsPanel p, int r)
            {
                // il titolo sta sopra la cascata: non toglie altezza al display e lascia passare i clic
                var tag = new Border { Background = new SolidColorBrush(Color.Parse("#9E0B0E16")), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 0), Margin = new Thickness(8, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Child = l };
                p.Pick += OnPick;
                var bd = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(0, r, 0, 0), Child = new Grid { Children = { p, tag } } };
                Grid.SetRow(bd, r);
                return bd;
            }
            panels.Children.Add(Pan(lblCur, cur, 0)); panels.Children.Add(Pan(lblPrev, prev, 1));
            disp.Children.Add(panels);
            var side = new StackPanel { Spacing = 6, Margin = new Thickness(4, 4), HorizontalAlignment = HorizontalAlignment.Center };
            var lblTone = new TextBlock { FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Width = 76 };
            Tr(() => lblTone.Text = Lang.T("Tono · Contrasto")); side.Children.Add(lblTone);
            sldTone = new Slider { Orientation = Orientation.Vertical, Minimum = -10, Maximum = 10, Value = set.GetD("ms_tono", 0), Height = 90, Width = 26, MinWidth = 0 };
            sldContrast = new Slider { Orientation = Orientation.Vertical, Minimum = 8, Maximum = 40, Value = set.GetD("ms_contrasto", 22), Height = 90, Width = 26, MinWidth = 0 };
            Tip(sldTone, "Tono: sposta il fondo della cascata"); Tip(sldContrast, "Contrasto: dB fra il fondo e il colore pieno");
            sldTone.ValueChanged += (s, e) => { cur.Tone = prev.Tone = sldTone.Value; set.Set("ms_tono", sldTone.Value); cur.Repaint(); prev.Repaint(); };
            sldContrast.ValueChanged += (s, e) => { cur.Contrast = prev.Contrast = 48 - sldContrast.Value; set.Set("ms_contrasto", sldContrast.Value); cur.Repaint(); prev.Repaint(); };
            cur.Tone = prev.Tone = sldTone.Value; cur.Contrast = prev.Contrast = 48 - sldContrast.Value;
            side.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Children = { sldTone, sldContrast } });
            var r2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            var t2d = TB("2D", "Cascata a due dimensioni (sempre, in questa versione)"); t2d.IsChecked = true; t2d.IsEnabled = false;
            var t1d = TB("1D", "Spettro a una dimensione: non ancora"); t1d.IsEnabled = false;
            r2.Children.Add(t2d); r2.Children.Add(t1d);
            var r3 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
            var d1 = TB("D1", "Profondità di decodifica 1 (quella di MSHV di serie)"); d1.IsChecked = true; d1.IsEnabled = false;
            var d2 = TB("D2", "Profondità 2: non ancora"); d2.IsEnabled = false;
            r3.Children.Add(d1); r3.Children.Add(d2);
            side.Children.Add(r2); side.Children.Add(r3);
            var sideB = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(1, 0, 0, 0), Child = side };
            Grid.SetColumn(sideB, 1); disp.Children.Add(sideB);
            var dispB = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(0, 0, 0, 1), Child = disp };
            Grid.SetRow(dispB, 0); g.Children.Add(dispB);

            // ---- riga sotto il display: decodifica, ZAP e NB2, cascata, salvataggi, watchdog
            var row1 = new DockPanel { Margin = new Thickness(8, 6, 8, 4), LastChildFill = false };
            var r1l = Row(6);
            tglDecAll = TB("Decodifica tutto", "Acceso: a fine periodo si decodifica tutto il periodo. Spento: solo i ping cliccati sul display.");
            tglDecAll.IsChecked = set.GetB("decodifica_tutto", true);
            tglDecAll.IsCheckedChanged += (s, e) => { rx.Monitor = tglDecAll.IsChecked == true; set.Set("decodifica_tutto", rx.Monitor); };
            rx.Monitor = tglDecAll.IsChecked == true;
            tglReal = TB("Tempo reale", "Acceso: in MSK144 il ping si decodifica appena arriva, senza aspettare la fine del periodo (come MSHV). Vale con l'audio dal vivo, non con i file WAV.");
            tglReal.IsChecked = set.GetB("tempo_reale", true);
            tglReal.IsCheckedChanged += (s, e) => { rx.Realtime = tglReal.IsChecked == true; set.Set("tempo_reale", rx.Realtime); };
            rx.Realtime = tglReal.IsChecked == true;
            chkZap = Chk("ZAP portanti", set.GetB("zap", false), "ZAP delle portanti: le portanti fisse (birdie, spurie) fra 200 e 2800 Hz si riconoscono dallo spettro medio e si tolgono con filtri notch stretti, al massimo 4 (come NBMODES). In MSK144 agisce anche il notch del decoder MSHV.");
            chkNb2 = Chk("NB2", set.GetB("nb2", false), "NB2 che risparmia i ping: si azzerano solo gli impulsi brevi (fino a circa 8 ms) molto sopra il rumore; un ping, lungo decine di millisecondi, non si tocca (come NBMODES).");
            chkZap.IsCheckedChanged += (s, e) => { rx.Zap = chkZap.IsChecked == true; rx.ResetCleaner(); ApplyDecoderOptions(); set.Set("zap", rx.Zap); };
            chkNb2.IsCheckedChanged += (s, e) => { rx.Nb2 = chkNb2.IsChecked == true; rx.ResetCleaner(); ApplyDecoderOptions(); set.Set("nb2", rx.Nb2); };
            numStart = Num(0, 1000, set.GetD("ms_inizio", 200), 50, 46, "Frequenza più bassa della cascata (Hz)");
            numBand = Num(1000, 2800, set.GetD("ms_banda", 2500), 100, 50, "Larghezza della cascata (Hz)");
            numStart.ValueChanged += (s, e) => ApplyWaterfallRange();
            numBand.ValueChanged += (s, e) => ApplyWaterfallRange();
            sldWhite = new Slider { Minimum = -10, Maximum = 10, Value = set.GetD("ms_riga_bianca", 0), Width = 72 }; sldWhite.Classes.Add("m");
            Tip(sldWhite, "Livello della riga bianca (curva di potenza)");
            bWhite = B("0 dB", "Livello della riga bianca (curva di potenza); clic: torna a 0 dB");
            sldWhite.ValueChanged += (s, e) => ApplyWhite();
            bWhite.Click += (s, e) => sldWhite.Value = 0;
            foreach (var c in new Control[] { tglDecAll, tglReal, chkZap, chkNb2, Sep(), LT("Inizio", MutedBrush, 12), numStart, LT("Banda", MutedBrush, 12), numBand, Sep(), LT("Riga bianca", MutedBrush, 12), sldWhite, bWhite }) r1l.Children.Add(c);
            row1.Children.Add(r1l);
            var r1r = Row(6);
            var bSave1 = B("Salva 1", "Salva il periodo corrente in un WAV (12000 Hz, mono, 16 bit)");
            var bSave2 = B("Salva 2", "Salva il periodo precedente in un WAV");
            bSave1.Click += async (s, e) => await SaveWav(cur);
            bSave2.Click += async (s, e) => await SaveWav(prev);
            tglWatchdog = TB("Watchdog TX", "Acceso: «Abilita TX» si spegne da solo se per i minuti scelti in Opzioni > Radio e audio non tocchi niente");
            tglWatchdog.IsChecked = set.GetB("watchdog", true);
            tglWatchdog.IsCheckedChanged += (s, e) => set.Set("watchdog", tglWatchdog.IsChecked == true);
            r1r.Children.Add(bSave1); r1r.Children.Add(bSave2); r1r.Children.Add(tglWatchdog);
            DockPanel.SetDock(r1r, Dock.Right); row1.Children.Add(r1r);
            Grid.SetRow(row1, 1); g.Children.Add(row1);

            // ---- decodifiche: Attivita' di banda (45%) e Frequenza RX (55%)
            var dec = new Grid { ColumnDefinitions = new ColumnDefinitions("45*,55*"), Margin = new Thickness(8, 0, 8, 0) };
            lblModeBox = T("MSK144", MutedBrush, 11);   // modo e sottomodo (ISCAT-A o B) accanto al titolo
            lstAll = DecList(rowsAll); lstRx = DecList(rowsRx);
            Control Pane(string title, ListBox l, int c)
            {
                var d = new DockPanel { Margin = new Thickness(c == 0 ? 0 : 4, 0, c == 0 ? 4 : 0, 0) };
                var t = Row(8); t.Height = 16; t.Children.Add(LT(title, MutedBrush, 11)); if (c == 0) t.Children.Add(lblModeBox); DockPanel.SetDock(t, Dock.Top);
                d.Children.Add(t); d.Children.Add(l);
                Grid.SetColumn(d, c);
                return d;
            }
            dec.Children.Add(Pane("Attività di banda", lstAll, 0));
            dec.Children.Add(Pane("Frequenza RX", lstRx, 1));
            Grid.SetRow(dec, 2); g.Children.Add(dec);

            // ---- pulsanti grandi, poi F Tol, Rx, Rapporto, T/R
            var row4 = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = false };
            var r4l = new WrapPanel { Orientation = Orientation.Horizontal };
            bMonitor = B("Monitor", "Acceso (verde): ascolta l'ingresso audio della radio. Clic per accendere o spegnere.");
            bMonitor.Click += (s, e) => { if (audio != null && !wavMode) { audio.Stop(); audio = null; UpdateMonitor(); Stato("Ascolto fermo"); } else { wavMode = false; StartAudio(); } };
            var bClr1 = B("Cancella 1", "Svuota Attività di banda"); bClr1.Click += (s, e) => rowsAll.Clear();
            var bClr2 = B("Cancella 2", "Svuota Frequenza RX"); bClr2.Click += (s, e) => rowsRx.Clear();
            var bDec = B("Decodifica", "Decodifica di nuovo il periodo precedente");
            bDec.Click += (s, e) => { var p = prev.Samples != null ? prev : cur; if (p.Samples != null) rx.StartDecode(p.Start, p.Samples, mode); else Stato("Nessun periodo da decodificare"); };
            var bReset = B("Reset QSO", "Il QSO riparte da Tx1"); bReset.Click += (s, e) => { SelectStep(0); lastRcvdReport = ""; };
            bStopTx = B("Ferma TX", "Ferma subito la trasmissione e spegne «Abilita TX»");
            bStopTx.Click += (s, e) => StopTx("Trasmissione fermata");
            bTune = B("Accorda", "Tono fisso alla frequenza Rx per regolare la potenza (al massimo 30 s; clic di nuovo per fermarlo)");
            bTune.Click += (s, e) => ToggleTune();
            bTxEnable = B("Abilita TX", "Trasmette il messaggio scelto (Tx1–Tx6) nel periodo TX scelto, finché non lo spegni. Non parte mai da solo.");
            bTxEnable.Click += (s, e) => ToggleTxEnable();
            bTxEnable.Classes.Add("go");
            foreach (var b in new Control[] { bMonitor, bDec, bClr1, bClr2, bReset, Sep(), bTxEnable, bStopTx, bTune }) { b.Margin = new Thickness(0, 0, 6, 0); r4l.Children.Add(b); }
            row4.Children.Add(r4l);
            var r4r = Row(5);
            numFtol = Num(20, 1000, set.GetD("df_tolleranza", 400), 20, 54, "Tolleranza in frequenza del decoder (Hz)");
            numRx = Num(500, 2500, set.GetD("rx_hz", 1500), 10, 60, "Frequenza di ricezione (Hz)");
            numFtol.ValueChanged += (s, e) => { set.Set("df_tolleranza", (double)(numFtol.Value ?? 400)); ApplyDecoderOptions(); };
            numRx.ValueChanged += (s, e) => { set.Set("rx_hz", (double)(numRx.Value ?? 1500)); ApplyDecoderOptions(); };
            txtReport = new TextBox { Text = set.Get("rapporto", "26"), Width = 40 }; txtReport.Classes.Add("m");
            Tip(txtReport, "Rapporto da mandare (MSK144: dB, es. -02 o +02; FSK441, JTMS, ISCAT, JT6M: 26, 27...)");
            txtReport.LostFocus += (s, e) => { set.Set("rapporto", (txtReport.Text ?? "").Trim()); MakeTxMessages(); };
            cmbTr = new ComboBox { ItemsSource = new[] { "15 s", "30 s" }, Width = 70 }; cmbTr.Classes.Add("m");
            Tip(cmbTr, "Durata del periodo (T/R)");
            cmbTr.SelectionChanged += (s, e) => { int p = cmbTr.SelectedIndex == 1 ? 30 : 15; if (p != rx.PeriodSec) { rx.PeriodSec = p; set.Set(PeriodKey(), p); ApplyPeriod(); } };
            r4r.Children.Add(T("F Tol", MutedBrush, 12)); r4r.Children.Add(numFtol);
            r4r.Children.Add(T("Rx", MutedBrush, 12)); r4r.Children.Add(numRx);
            r4r.Children.Add(T("T/R", MutedBrush, 12)); r4r.Children.Add(cmbTr);
            DockPanel.SetDock(r4r, Dock.Right); row4.Children.Add(r4r);
            Grid.SetRow(row4, 3); g.Children.Add(row4);

            // ---- scheda: Tx1-Tx6 in griglia 2x3, Corrispondente, Volumi
            var card = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,204") };
            var txg = new Grid { ColumnDefinitions = new ColumnDefinitions("170,34,170,34"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), Margin = new Thickness(8, 8, 2, 4) };
            int[] order = { 0, 2, 1, 3, 4, 5 };   // Tx1 Tx3 / Tx2 Tx4 / Tx5 Tx6, come il bozzetto
            for (int k = 0; k < 6; k++)
            {
                int i = order[k];
                txBoxes[i] = new TextBox { FontFamily = new FontFamily(Mono), Margin = new Thickness(0, 0, 3, 3) }; txBoxes[i].Classes.Add("m");
                txButtons[i] = B("Tx" + (i + 1)); { var bt = txButtons[i]; Tr(() => ToolTip.SetTip(bt, Lang.T("Sceglie questo messaggio per la trasmissione.") + " " + Lang.T(Tappa2))); }
                txButtons[i].Margin = new Thickness(0, 0, 6, 3); txButtons[i].HorizontalAlignment = HorizontalAlignment.Stretch; txButtons[i].HorizontalContentAlignment = HorizontalAlignment.Center; txButtons[i].Padding = new Thickness(2, 3);
                int ii = i;
                txButtons[i].Click += (s, e) => SelectStep(ii);
                Grid.SetRow(txBoxes[i], k / 2); Grid.SetColumn(txBoxes[i], (k % 2) * 2);
                Grid.SetRow(txButtons[i], k / 2); Grid.SetColumn(txButtons[i], (k % 2) * 2 + 1);
                txg.Children.Add(txBoxes[i]); txg.Children.Add(txButtons[i]);
            }
            var opts = Row(5);
            var chkTxCq = Chk("Tx CQ", false, Tappa2, false);
            chkTx1 = Chk("Tx 1°", txFirst == 1, "Trasmissione nel primo periodo (spento: nel secondo)");
            chkTx1.IsCheckedChanged += (s, e) => SetTxFirst(chkTx1.IsChecked == true ? 1 : 2);
            var chkLock = Chk("Blocca", false, Tappa2, false);
            chkSwl = Chk("SWL", set.GetB("msk_swl", false), "MSK144: decodifica anche i messaggi brevi (MSK40) dei QSO altrui, come MSHV");
            chkSh = Chk("Sh", set.GetB("msk_sh", false), "MSK144: messaggi brevi MSK40 (Sh), come MSHV");
            chkSwl.IsCheckedChanged += (s, e) => { set.Set("msk_swl", chkSwl.IsChecked == true); ApplyDecoderOptions(); };
            chkSh.IsCheckedChanged += (s, e) => { set.Set("msk_sh", chkSh.IsChecked == true); ApplyDecoderOptions(); };
            foreach (var c in new Control[] { chkTxCq, chkTx1, chkLock, chkSwl, chkSh, LT("Rapp.", MutedBrush, 12), txtReport }) opts.Children.Add(c);
            opts.Margin = new Thickness(0, 2, 0, 0);
            Grid.SetRow(opts, 3); Grid.SetColumnSpan(opts, 4); txg.Children.Add(opts);
            card.Children.Add(txg);

            var dx = new StackPanel { Spacing = 5 };
            var dxr = Row(6);
            txtDxCall = new TextBox { Width = 92, FontWeight = FontWeight.Bold }; txtDxCall.Classes.Add("m"); Tr(() => txtDxCall.Watermark = Lang.T("nominativo"));
            txtDxGrid = new TextBox { Width = 66 }; txtDxGrid.Classes.Add("m"); Tr(() => txtDxGrid.Watermark = Lang.T("locatore"));
            Tip(txtDxCall, "Nominativo del corrispondente (doppio clic su una decodifica per prenderlo da lì)");
            Tip(txtDxGrid, "Locatore del corrispondente");
            txtDxCall.LostFocus += (s, e) => OnDxChanged(); txtDxGrid.LostFocus += (s, e) => OnDxChanged();
            txtDxCall.KeyDown += (s, e) => { if (e.Key == Key.Enter) OnDxChanged(); };
            txtDxGrid.KeyDown += (s, e) => { if (e.Key == Key.Enter) OnDxChanged(); };
            var bLook = B("Cerca", "Cerca il locatore del nominativo nell'archivio CALL3");
            bLook.Click += (s, e) => { txtDxGrid.Text = ""; OnDxChanged(true); };
            var bAdd = B("Aggiungi", "Memorizza nominativo e locatore nell'archivio CALL3 (dalla grafica di YA-MS, «Memorizza»)", false);
            var bDxClear = B("Cancella", "Svuota nominativo, locatore, rapporto ricevuto e direzione, e torna a Tx1. L'archivio, il log e l'antenna non si toccano.");
            bDxClear.Click += (s, e) => ClearDx(0);
            foreach (var c in new Control[] { txtDxCall, txtDxGrid, bLook, bAdd, bDxClear }) dxr.Children.Add(c);
            dx.Children.Add(dxr);
            lblDxInfo = T("", ForeBrush, 12);
            dx.Children.Add(lblDxInfo);
            var aims = Row(6);
            for (int i = 0; i < 3; i++)
            {
                Aim a = (Aim)i;
                aimButtons[i] = TB(""); { var bt = aimButtons[i]; Tr(() => ToolTip.SetTip(bt, Lang.F("{0}. Clic: manda questa direzione al rotore scelto in Opzioni > Rotore.", HotSpots.Aiuto(a)))); }
                aimButtons[i].Click += async (s, e) => await ChooseAim(a);
                aims.Children.Add(aimButtons[i]);
            }
            dx.Children.Add(aims);
            var dxb = Row(6);
            tglAutoSeq = TB("Auto Seq", "Passa da solo al messaggio successivo quando il corrispondente ti risponde (rapporto, R+rapporto, RR73/RRR, 73). In FSK441, JTMS, ISCAT e JT6M, se le parole sono rovinate, il messaggio lo riconosce la rete neurale.");
            tglAutoSeq.IsChecked = set.GetB("auto_seq", true);
            tglAutoSeq.IsCheckedChanged += (s, e) => set.Set("auto_seq", tglAutoSeq.IsChecked == true);
            bCq = B("Rientro CQ", "Torna a chiamare CQ (Tx6) e svuota il corrispondente");
            bCq.Click += (s, e) => ClearDx(5);
            bLogQso = B("Log QSO", "Scrive il QSO nel log (data/ya-ping_log.adi, formato ADIF)");
            bLogQso.Click += (s, e) => LogQso();
            dxb.Children.Add(tglAutoSeq); dxb.Children.Add(bCq); dxb.Children.Add(bLogQso);
            dx.Children.Add(dxb);
            lblStatus = new TextBlock { FontSize = 11, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 2 };
            dx.Children.Add(lblStatus);
            var dxB = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(8, 8, 8, 4), Child = dx };
            Grid.SetColumn(dxB, 1); card.Children.Add(dxB);

            var vol = new StackPanel { Spacing = 8 };
            Control VolRow(string name, bool on)
            {
                var r = Row(6);
                var l = LT(name, MutedBrush, 12); l.Width = 50;
                var s = new Border { Width = LevelWidth, Height = 4, Background = EdgeBrush, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 };
                var v = T("—", MutedBrush, 11);
                Tr(() => ToolTip.SetTip(r, Lang.T(Tappa2) + " " + Lang.T("Il volume di ricezione si regola sulla radio o sul mixer del sistema.")));
                r.Children.Add(l); r.Children.Add(s); r.Children.Add(v);
                return r;
            }
            vol.Children.Add(VolRow("Vol RX", false)); vol.Children.Add(VolRow("AGC", false));
            var tvr = Row(6);
            var tvl = LT("Vol TX", MutedBrush, 12); tvl.Width = 50;
            sldTxLevel = new Slider { Minimum = 0, Maximum = 100, Value = set.GetD("tx_livello", 50), Width = LevelWidth }; sldTxLevel.Classes.Add("m");
            var tvv = T(((int)sldTxLevel.Value) + " %", MutedBrush, 11);
            Tip(sldTxLevel, "Livello dell'audio in trasmissione: alzalo finché la radio arriva alla potenza giusta senza ALC (prova con «Accorda»)");
            sldTxLevel.ValueChanged += (s, e) => { tx.Level = sldTxLevel.Value / 100.0; tvv.Text = ((int)sldTxLevel.Value) + " %"; set.Set("tx_livello", Math.Round(sldTxLevel.Value)); };
            tvr.Children.Add(tvl); tvr.Children.Add(sldTxLevel); tvr.Children.Add(tvv);
            vol.Children.Add(tvr);
            var lv = Row(6);
            var lvl = LT("Livello", MutedBrush, 12); lvl.Width = 50;
            var lvBar = new Border { Width = LevelWidth, Height = 6, Background = EdgeBrush, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
            levelFill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.Parse("#22C55E")), CornerRadius = new CornerRadius(3) };
            lvBar.Child = levelFill;
            Tip(lvBar, "Livello dell'audio in ingresso (da tenere a metà, AGC della radio spento)");
            lv.Children.Add(lvl); lv.Children.Add(lvBar);
            vol.Children.Add(lv);
            // pulsanti GitHub e Ko-fi: aprono la pagina nel browser
            var web = Row(6);
            foreach (var (testo, url) in new[] { ("GitHub", "https://github.com/" + Updater.Repo), ("♥ Ko-fi", "https://ko-fi.com/ic8tem") })
            {
                var bl = B(testo); ToolTip.SetTip(bl, url);
                bl.Click += (s, e) => { try { Dialogs.OpenWithDefaultApp(url); } catch { } };
                web.Children.Add(bl);
            }
            vol.Children.Add(web);
            var volB = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(8, 10, 8, 4), Child = vol };
            Grid.SetColumn(volB, 2); card.Children.Add(volB);
            var cardB = new Border { BorderBrush = LineBrush, BorderThickness = new Thickness(0, 1, 0, 0), Child = card };
            Grid.SetRow(cardB, 4); g.Children.Add(cardB);
            return g;
        }

        ListBox DecList(ObservableCollection<DecodeRow> src)
        {
            var l = new ListBox { ItemsSource = src };
            l.Classes.Add("dec");
            l.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<DecodeRow>((r, ns) =>
            {
                var t = new TextBlock { FontFamily = new FontFamily(Mono), FontSize = 12, Padding = new Thickness(4, 0), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White };
                var b = new Border { Child = t };
                if (r != null)
                {
                    t.Text = r.Line;
                    switch (r.Kind)
                    {
                        case RowKind.Cq: b.Background = new SolidColorBrush(Color.Parse("#22E000")); t.Foreground = Brushes.Black; break;
                        case RowKind.ToMe: b.Background = new SolidColorBrush(Color.Parse("#FF4A3C")); t.Foreground = Brushes.Black; break;
                        case RowKind.Tx: b.Background = new SolidColorBrush(Color.Parse("#FFFF3C")); t.Foreground = Brushes.Black; break;
                        case RowKind.Header: t.Foreground = new SolidColorBrush(Color.Parse("#BFBFBF")); break;
                    }
                }
                return b;
            });
            l.DoubleTapped += (s, e) => { if (l.SelectedItem is DecodeRow r && r.Kind != RowKind.Header && r.Kind != RowKind.Tx) TakeDx(r); };
            return l;
        }

        // la vista si stringe sugli schermi piccoli (1024x768, 1024x600)
        void Relayout()
        {
            double h = Bounds.Height;
            if (h <= 0) return;
            dispRow.Height = new GridLength(h >= 760 ? 256 : h >= 680 ? 216 : 176);
            sldTone.Height = sldContrast.Height = h >= 760 ? 110 : h >= 680 ? 90 : 62;
        }

        // ------------------------------------------------------------------ pillole MSHV | YA-MS
        void ShowMshv()
        {
            mshvView.IsVisible = true; yamsHost.IsVisible = false;
            pillMshv.IsChecked = true; pillYams.IsChecked = false;
            newWhileYams = 0; toMeWhileYams = false; UpdatePills();
            ShowDxInfo();   // la distanza dei punti HOT può essere cambiata nella grafica di YA-MS
            set.Set("vista", "mshv");
        }

        public void ShowYams()
        {
            try
            {
                if (yams == null)
                {
                    YAMS.MainWindow.HostWindow = this;
                    YAMS.MainWindow.Rotor = TurnTo;
                    YAMS.MainWindow.AimChosen = (k, a) => { if (k == aimKey) { aim = a; UpdateAims(); } };
                    YAMS.MainWindow.Reembed = w => { yams = w; yamsHost.Content = w.TakeContent(); w.StartEmbedded(); SyncYamsDx(); CambiaLingua(); };
                    yams = new YAMS.MainWindow();
                    yamsHost.Content = yams.TakeContent();
                    yams.StartEmbedded();
                    SyncYamsDx();
                }
                mshvView.IsVisible = false; yamsHost.IsVisible = true;
                pillMshv.IsChecked = false; pillYams.IsChecked = true;
                newWhileYams = 0; toMeWhileYams = false; UpdatePills();
                set.Set("vista", "yams");
            }
            catch (Exception ex) { Stato("Grafica di YA-MS: {0}", ex.Message); ShowMshv(); }
        }

        void SyncYamsDx()
        {
            try { yams?.SetBand(bandMhz); } catch { }
            try { if (aim != Aim.None) Avalonia.Threading.Dispatcher.UIThread.Post(() => yams?.SetAim(aimKey, aim)); } catch { }
            try { yams?.SetCorrespondent((txtDxCall.Text ?? "").Trim().ToUpperInvariant(), (txtDxGrid.Text ?? "").Trim().ToUpperInvariant()); } catch { }
        }

        void UpdatePills()
        {
            if (txNow) { pillMshv.Content = Lang.T("MSHV · in onda"); if (!pillMshv.Classes.Contains("alert")) pillMshv.Classes.Add("alert"); return; }
            pillMshv.Classes.Remove("alert");
            if (yamsHost.IsVisible && newWhileYams > 0)
            {
                var badge = new Border { Background = new SolidColorBrush(Color.Parse(toMeWhileYams ? "#FF4A3C" : "#FFD21F")), CornerRadius = new CornerRadius(8), Padding = new Thickness(5, 0), Margin = new Thickness(5, 0, 0, 0),
                    Child = new TextBlock { Text = newWhileYams == 1 ? Lang.F("{0} nuova", newWhileYams) : Lang.F("{0} nuove", newWhileYams), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black } };
                pillMshv.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = "MSHV" }, badge } };
            }
            else pillMshv.Content = "MSHV";
        }

        // ------------------------------------------------------------------ banda, modo, frequenza, periodo
        string PeriodKey() => "periodo_" + bandMhz + "_" + mode;

        double FreqFor(int mhz, MsMode m)
        {
            double f = set.GetD(Bands.Key(mhz, m), 0);
            if (f > 0) return f;
            return Bands.DefaultFreq(mhz, m, set.GetB("italia", true));
        }

        void ApplyBandMode(bool save)
        {
            int bi = Array.FindIndex(BandNames, b => b.mhz == bandMhz);
            if (cmbBand.SelectedIndex != bi) cmbBand.SelectedIndex = bi;
            int mi = Array.IndexOf(Bands.Modes, mode);
            if (cmbMode.SelectedIndex != mi) cmbMode.SelectedIndex = mi;
            double f = FreqFor(bandMhz, mode);
            lblFreq.Text = f > 0 ? FormatFreq(f) : bandMhz + " MHz";
            lblModeBox.Text = mode == MsMode.ISCAT ? "ISCAT-" + IscatSub() : mode.ToString();
            rx.PeriodSec = (int)set.GetD(PeriodKey(), Bands.DefaultPeriod(bandMhz, mode));
            rx.Mode = mode;
            ApplyPeriod();
            ApplyDecoderOptions();
            SetTxFirst(txFirst);
            MakeTxMessages();
            chkSh.IsEnabled = chkSwl.IsEnabled = tglReal.IsEnabled = mode == MsMode.MSK144;
            if (txEnabled && !BandTxAllowed()) StopTx("Trasmissione spenta su {0} (Opzioni > Modi e frequenze)", BandName(bandMhz));
            UpdateTxButtons();
            SendCatFreq();
            if (save) { set.Set("banda", bandMhz); set.Set("modo", mode.ToString()); SaveSettings(); }
            YAMS.PathModel.FreqMHz = bandMhz;
            try { yams?.SetBand(bandMhz); } catch { }
        }

        static string FormatFreq(double mhz)
        {
            long hz = (long)Math.Round(mhz * 1e6);
            string s = (hz / 1000000).ToString(CultureInfo.InvariantCulture) + "," + (hz / 1000 % 1000).ToString("000") + " " + (hz % 1000).ToString("000");
            return s;
        }

        char IscatSub()
        {
            if (iscatForzato != '\0') return iscatForzato;
            return set.Get("iscat", bandMhz <= 70 ? "A" : "B") == "B" ? 'B' : 'A';
        }

        void ApplyPeriod()
        {
            cmbTr.SelectedIndex = rx.PeriodSec == 30 ? 1 : 0;
            cur.PeriodSec = prev.PeriodSec = rx.PeriodSec;
            cur.Clear(); prev.Clear();
            cur.Start = prev.Start = DateTime.MinValue;
        }

        void ApplyWaterfallRange()
        {
            double lo = (double)(numStart.Value ?? 200), bw = (double)(numBand.Value ?? 2500);
            double hi = Math.Min(2800, lo + bw);
            cur.FLow = prev.FLow = lo; cur.FHigh = prev.FHigh = hi;
            set.Set("ms_inizio", lo); set.Set("ms_banda", bw);
            cur.Repaint(); prev.Repaint();
        }

        void ApplyWhite()
        {
            double v = Math.Round(sldWhite.Value);
            cur.WhiteDb = prev.WhiteDb = v;
            bWhite.Content = (v > 0 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture) + " dB";
            set.Set("ms_riga_bianca", v);
            cur.InvalidateVisual(); prev.InvalidateVisual();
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
            o.IscatSubmode = IscatSub();
            o.MskZap = o.Zap = chkZap?.IsChecked == true;
            o.MskNoiseBlanker = chkNb2?.IsChecked == true ? 1 : 0;   // NB2: in MSK144 anche il blanker a impulsi del decoder MSHV
            o.Deep = Math.Min(3, Math.Max(1, (int)set.GetD("msk_profondita", 1)));   // tempo reale: 1 ping brevi (come MSHV), 2 e 3 anche medie di 4-7 trame
            o.MskShort = chkSh?.IsChecked == true;
            o.MskSwl = chkSwl?.IsChecked == true;
        }

        void SetTxFirst(int p)
        {
            txFirst = p == 2 ? 2 : 1;
            lblTxPer.Text = Lang.F("TX {0}° periodo", txFirst);
            if (chkTx1 != null && chkTx1.IsChecked != (txFirst == 1)) chkTx1.IsChecked = txFirst == 1;
        }

        async Task EditFreq()
        {
            var tb = new TextBox { Text = FreqFor(bandMhz, mode).ToString("0.000###", CultureInfo.InvariantCulture), Width = 140 };
            var w = SmallDialog(Lang.F("Frequenza (MHz) per {0} in {1}", BandName(bandMhz), mode), tb, out var ok);
            await w.ShowDialog(this);
            if (!ok()) return;
            if (double.TryParse((tb.Text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double f) && f > 1)
            {
                set.Set(Bands.Key(bandMhz, mode), f);
                ApplyBandMode(true);
            }
        }

        Window SmallDialog(string title, Control body, out Func<bool> ok)
        {
            bool res = false;
            var w = new Window { Title = title, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = BgBrush, Foreground = ForeBrush };
            w.Styles.Add(new StyleInclude(new Uri("avares://YA-PING/")) { Source = new Uri("avares://YA-PING/src/Ping/MshvStyles.axaml") });
            var bOk = new Button { Content = "OK" }; bOk.Classes.Add("m"); bOk.Classes.Add("on"); var bNo = new Button { Content = Lang.T("Annulla") }; bNo.Classes.Add("m");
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

        // ------------------------------------------------------------------ messaggi Tx1-Tx6 (solo testo: niente trasmissione)
        void MakeTxMessages()
        {
            string me = set.Get("mio_nominativo", "").ToUpperInvariant(), dx = (txtDxCall?.Text ?? "").Trim().ToUpperInvariant();
            string rep = (txtReport?.Text ?? "").Trim();
            bool msk = mode == MsMode.MSK144;
            if (msk) { if (!System.Text.RegularExpressions.Regex.IsMatch(rep, @"^[+-]\d\d$")) rep = "+02"; }
            else if (!System.Text.RegularExpressions.Regex.IsMatch(rep, @"^\d\d$")) rep = "26";   // rapporto IARU
            // le macro di Opzioni > Macro, come MSHV: serie A per i modi a testo libero, serie B per MSK144
            macros = MsMacros.Load(k => set.Get(k, ""));
            var f = MsSeq.Fields(macros, !msk, me, dx, MyGrid(), rep, FreqFor(bandMhz, mode));
            sentReport = f.Report;
            string[] m = msk ? macros.B : macros.A;
            for (int i = 0; i < 6; i++) { string t = me == "" ? "" : MsSeq.Expand(m[i], f); txBoxes[i].Text = msk ? t : MsSeq.CleanTx(t, mode == MsMode.JTMS || mode == MsMode.ISCAT); }
            SelectStep(curStep);
        }

        MsMacros macros = MsMacros.Load(k => ""); string sentReport = "";

        void SelectStep(int k)
        {
            lastUserAction = DateTime.UtcNow;
            curStep = Math.Max(0, Math.Min(5, k));
            for (int i = 0; i < 6; i++) { if (i == curStep) { if (!txButtons[i].Classes.Contains("on")) txButtons[i].Classes.Add("on"); } else txButtons[i].Classes.Remove("on"); }
        }

        // ------------------------------------------------------------------ corrispondente
        string MyGrid()
        {
            string g = set.Get("mio_locatore", "");
            if (g == "") try { g = new Config(Path.Combine(dataDir, "config.ini")).Get("mio_locator", ""); } catch { }
            return g.Trim().ToUpperInvariant();
        }

        void LoadDx()
        {
            txtDxCall.Text = set.Get("dx_nominativo", "");
            txtDxGrid.Text = set.Get("dx_locatore", "");
            LoadHotSettings();
            ShowDxInfo();
            ApplyDecoderOptions();
            MakeTxMessages();
        }

        void OnDxChanged(bool force = false)
        {
            string call = (txtDxCall.Text ?? "").Trim().ToUpperInvariant(), grid = (txtDxGrid.Text ?? "").Trim().ToUpperInvariant();
            txtDxCall.Text = call; txtDxGrid.Text = grid;
            if (grid == "" && call != "")
            {
                try { var c = CallDb.Lookup(call); if (!string.IsNullOrEmpty(c)) { txtDxGrid.Text = grid = c; } else if (force) Stato("{0}: locatore non trovato nell'archivio CALL3", call); } catch { }
            }
            if (!force && call == set.Get("dx_nominativo", "") && grid == set.Get("dx_locatore", "")) return;
            set.Set("dx_nominativo", call); set.Set("dx_locatore", grid);
            ShowDxInfo();
            ApplyDecoderOptions();
            MakeTxMessages();
            SyncYamsDx();
        }

        /// <summary>«Cancella» (passo 0) e «Rientro CQ» (passo 5): svuota il corrispondente. L'antenna non si muove.</summary>
        void ClearDx(int step)
        {
            if (step != 5 && txEnabled) StopTx("Corrispondente cancellato: «Abilita TX» spento");   // niente messaggi senza nominativo in onda
            else if (step != 5) Stato("Corrispondente cancellato");
            txtDxCall.Text = ""; txtDxGrid.Text = ""; lastRcvdReport = ""; seqNote = null;
            aim = Aim.None; aimKey = "";
            SelectStep(step);
            OnDxChanged(true);
        }

        // ------------------------------------------------------------------ direzione d'antenna: diretta, HOT A, HOT B
        // La scelta vale per il corrispondente (nominativo e quadrato): se cambia si toglie, e l'antenna non gira mai da sola
        void UpdateAims()
        {
            string key = HotSpots.Key(txtDxCall.Text, txtDxGrid.Text);
            if (key != aimKey || hot == null || aim != Aim.None && !hot.Has(aim)) aim = Aim.None;
            aimKey = key;
            for (int i = 0; i < 3; i++)
            {
                Aim a = (Aim)i; bool ok = hot != null && hot.Has(a);
                aimButtons[i].Content = HotSpots.Name(a) + (ok ? " " + hot.Az(a) + "°" : "");
                aimButtons[i].IsEnabled = ok; aimButtons[i].IsChecked = ok && aim == a;
            }
        }

        // in trasmissione, e con «Abilita TX» acceso (può partire mentre l'antenna gira), al rotore non si manda niente
        string RotorBlock() => txEnabled || tuning || tx.Busy ? Lang.T("Rotore fermo: spegni «Abilita TX» prima di girare l'antenna") : null;

        bool aimBusy;
        async Task ChooseAim(Aim a)
        {
            var h = hot;
            if (h == null || !h.Has(a)) { UpdateAims(); return; }
            string key = aimKey;
            bool keep = await TurnTo(txtDxCall.Text, a, h, () => key == aimKey && ReferenceEquals(h, hot), s => StatoTesto(s));
            if (keep && key == aimKey) { aim = a; yams?.SetAim(key, a); }
            UpdateAims();
        }

        // stessa strada per la Vista MSHV e per la colonna di YA-MS; vero se la direzione resta scelta
        async Task<bool> TurnTo(string call, Aim a, HotSpots h, Func<bool> same, Action<string> say)
        {
            if (aimBusy) return false;
            aimBusy = true;
            try
            {
                string prog = RotorLink.Program(set), dove = HotSpots.Name(a) + " " + h.Az(a) + "°";
                if (prog == "") { say(Lang.F("{0} scelta. Per girare l'antenna scegli YA-ROT o PstRotator in ☰ > Opzioni > Rotore", dove)); return true; }
                string no = RotorBlock();
                if (no != null) { say(no); return false; }
                if (set.GetB("rotore_conferma", true))
                {
                    var w = SmallDialog(Lang.T("Girare l'antenna?"), T(call + "  " + Lang.F("{0}  con {1}", dove, prog)), out var ok);
                    await w.ShowDialog(this);
                    if (!ok()) { say(Lang.T("Rotore: niente inviato")); return false; }
                    no = RotorBlock();
                    if (no != null) { say(no); return false; }
                    if (!same()) { say(Lang.T("Rotore: il corrispondente è cambiato, niente inviato")); return false; }
                }
                string host = set.Get("rotore_host", "127.0.0.1"); int port = (int)set.GetD("rotore_porta", RotorLink.DefaultPort), az = h.Az(a);
                string err = await Task.Run(() => RotorLink.Send(host, port, az));
                if (err != null) { say(Lang.F("Rotore: {0}", err)); return false; }
                say(Lang.F("Rotore: {0} inviato a {1}", dove, prog));
                return true;
            }
            finally { aimBusy = false; }
        }

        // distanza dei punti HOT scelta nella grafica di YA-MS: finché non è aperta si legge dalle sue impostazioni
        void LoadHotSettings()
        {
            if (yams != null) return;
            try { var c = new Config(Path.Combine(dataDir, "config.ini")); PathModel.HotSpotAuto = c.GetB("hot_spot_auto", true); PathModel.HotSpotOffsetKm = Math.Max(30, Math.Min(400, c.GetD("hot_spot_km", 150))); } catch { }
        }

        void ShowDxInfo()
        {
            hot = null;
            string g1 = MyGrid(), g2 = (txtDxGrid.Text ?? "").Trim().ToUpperInvariant();
            if (Astro.TryLocator(g1, out LatLon a) && Astro.TryLocator(g2, out LatLon b))
            {
                hot = HotSpots.Compute(a, b);
                lblDxInfo.Text = (txtDxCall.Text ?? "") + " · " + g2 + " · az " + Astro.Bearing(a, b).ToString("F0") + "° · " + Astro.DistanceKm(a, b).ToString("F0") + " km";
            }
            else lblDxInfo.Text = g2 == "" ? Lang.T("scrivi nominativo e locatore") : !Astro.TryLocator(g2, out _) ? Lang.T("locatore non valido") : Lang.T("scrivi il tuo locatore in Opzioni > Stazione");
            UpdateAims();
        }

        void TakeDx(DecodeRow r)
        {
            string me = set.Get("mio_nominativo", "").ToUpperInvariant();
            string[] w = r.Msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string call = null, grid = null; int passo = r.ToMe ? 1 : 0;
            if (mode != MsMode.MSK144)   // testo ripetuto e rovinato: vince il nominativo che ricorre di più; il passo viene dal messaggio
            {
                var p = MsSeq.Pick(r.Msg, me, macros.Kind);
                if (p.HisCall == "") return;
                call = p.HisCall; passo = p.Ntx - 1;
                if (p.ReportRcvd != "") lastRcvdReport = p.ReportRcvd;
            }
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
            SelectStep(passo);
        }

        static bool LooksLikeCall(string s)
        {
            if (s.Length < 3 || s.Length > 11) return false;
            bool dig = false, let = false;
            foreach (char c in s) { if (char.IsDigit(c)) dig = true; else if (char.IsLetter(c)) let = true; else if (c != '/') return false; }
            return dig && let && !(s.Length == 4 && char.IsLetter(s[0]) && char.IsLetter(s[1]) && char.IsDigit(s[2]) && char.IsDigit(s[3]));
        }

        // ------------------------------------------------------------------ audio, WAV, decodifiche
        void StartAudio()
        {
            audio?.Stop();
            wavMode = false;
            audio = AudioInput.Create();
            audio.Samples += x => rx.Feed(x);
            string dev = set.Get("audio_ingresso", "predefinito");
            if (!audio.Start(dev)) { Stato("Audio: {0}. Scegli l'ingresso in ☰ > Opzioni > Radio e audio.", audio.Error ?? (object)new Frase("non disponibile")); audio = null; }
            else Stato("In ascolto: {0}", dev == "predefinito" ? (object)new Frase("predefinito") : dev);
            UpdateMonitor();
        }

        void UpdateMonitor()
        {
            bool on = audio != null && audio.Error == null && !wavMode;
            if (on) { if (!bMonitor.Classes.Contains("on")) bMonitor.Classes.Add("on"); } else bMonitor.Classes.Remove("on");
        }

        async Task OpenWav()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Lang.T("Apri un WAV"), AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("WAV") { Patterns = new[] { "*.wav", "*.WAV" } } }
            });
            if (files == null || files.Count == 0) return;
            string p = files[0].TryGetLocalPath();
            if (p != null) DecodeWav(p);
        }

        async Task SaveWav(MsPanel p)
        {
            if (p.Samples == null || p.Samples.Length == 0) { Stato("Nessun audio da salvare in questo pannello (il periodo corrente si salva quando è finito)"); return; }
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Lang.T("Salva il periodo in un WAV"), SuggestedFileName = (p.Start == DateTime.MinValue ? "periodo" : p.Start.ToString("yyMMdd_HHmmss")) + ".wav",
                FileTypeChoices = new[] { new FilePickerFileType("WAV") { Patterns = new[] { "*.wav" } } }
            });
            string path = f?.TryGetLocalPath();
            if (path == null) return;
            try { Wav.Write(path, p.Samples, RxEngine.Fs); Stato("Salvato {0}", Path.GetFileName(path)); }
            catch (Exception ex) { StatoTesto("WAV: " + ex.Message); }
        }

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
                audio?.Stop(); audio = null;
                wavMode = true; UpdateMonitor();
                short[] s = Wav.Read(path, out int rate);
                short[] orig = rate == 11025 && !rx.Zap && !rx.Nb2 ? s : null; // WAV a 11025 Hz: ai decoder JT6M/ISCAT/FSK441/JTMS va l'originale
                if (rate == 11025)
                {
                    int n = (int)((long)s.Length * 12000 / 11025); var y = new short[n];
                    for (int i = 0; i < n; i++) { double t = i * 11025.0 / 12000.0; int k = (int)t; double a = t - k; y[i] = (short)(k + 1 < s.Length ? s[k] * (1 - a) + s[k + 1] * a : s[Math.Min(k, s.Length - 1)]); }
                    s = y;
                }
                if (rx.Zap || rx.Nb2) s = MsCleaner.ProcessOnce(s, rx.Zap, rx.Nb2);
                int per = s.Length > 16 * 12000 ? 30 : 15;
                if (per != rx.PeriodSec) { rx.PeriodSec = per; }
                ApplyPeriod();
                string name = Path.GetFileNameWithoutExtension(path);
                DateTime t0 = DateTime.UtcNow.Date;
                var mt = System.Text.RegularExpressions.Regex.Match(name, @"(\d{6})_(\d{4,6})");
                if (mt.Success)
                {
                    string hh = mt.Groups[2].Value.PadRight(6, '0');
                    if (DateTime.TryParseExact(hh, "HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var tt)) t0 = tt;
                }
                var cols = rx.SpectrumOf(s);
                cur.SetFloor(cols);
                foreach (var c in cols) cur.AddColumn(c);
                cur.Start = t0; cur.Samples = s;
                cur.Flush();
                titCur = new Frase("File {0} · {1}", Path.GetFileName(path), t0.ToString("HHmmss")); titPrev = new Frase("Periodo precedente");
                lblCur.Text = titCur.ToString(); lblPrev.Text = titPrev.ToString();
                Stato("Decodifica di {0} in {1}...", Path.GetFileName(path), mode);
                rx.StartDecode(t0, s, mode, false, orig);
            }
            catch (Exception ex) { StatoTesto("WAV: " + ex.Message); }
        }

        void OnPick(MsPanel p, double t, bool wide)
        {
            if (p.Samples == null) { Stato(p == cur && !wavMode ? "Il periodo corrente si decodifica quando è finito: clicca sul periodo precedente" : "Nessun audio in questo pannello"); return; }
            if (rx.Busy) { Stato("Decodifica in corso: riprova fra un attimo"); return; }
            Stato(wide ? "Decodifica del ping a {0} s (finestra doppia)..." : "Decodifica del ping a {0} s (finestra stretta)...", t.ToString("0.0", CultureInfo.CurrentCulture));
            rx.StartPick(p.Start, p.Samples, mode, t, wide);
        }

        readonly Dictionary<DateTime, HashSet<string>> seen = new Dictionary<DateTime, HashSet<string>>();

        readonly Dictionary<DateTime, List<(string Msg, double T)>> liveSeen = new Dictionary<DateTime, List<(string Msg, double T)>>();   // righe gia' date in tempo reale

        void OnDecoded(DateTime start, MsMode m, List<MsDecode> list, double ms, bool pick, bool live = false)
        {
            if (live && (wavMode || mode != m)) return;   // nel frattempo si e' aperto un WAV o cambiato modo
            if (!liveSeen.TryGetValue(start, out var lv)) { lv = new List<(string Msg, double T)>(); liveSeen[start] = lv; if (liveSeen.Count > 6) liveSeen.Remove(liveSeen.Keys.Min()); }
            int already = 0; seqNote = null;
            string me = set.Get("mio_nominativo", "");
            string dx = (txtDxCall.Text ?? "").Trim().ToUpperInvariant();
            MsPanel panel = cur.Start == start ? cur : prev.Start == start ? prev : null;
            if (!seen.TryGetValue(start, out var hs)) { hs = new HashSet<string>(); seen[start] = hs; if (seen.Count > 6) seen.Remove(seen.Keys.Min()); }
            int n = 0;
            foreach (var d in list)
            {
                var r = DecodeRow.From(m, d, me);
                if (string.IsNullOrWhiteSpace(r.Msg)) continue;
                // a fine periodo non si ripete il ping gia' scritto in tempo reale (i due tempi possono differire di qualche decimo)
                if (live) lv.Add((r.Msg, r.TSec));
                else if (lv.Any(x => x.Msg == r.Msg && Math.Abs(x.T - r.TSec) <= 1.0)) { already++; continue; }
                string key = r.Msg + "|" + Math.Round(r.TSec * 2);
                if (!hs.Add(key)) continue;   // un clic che ritrova la stessa riga non la ripete
                if (start != lastHeader)
                {
                    lastHeader = start;
                    rowsAll.Add(new DecodeRow { Kind = RowKind.Header, Line = "------ " + (wavMode ? DateTime.UtcNow : start).ToString("yyyy-MM-dd") + "  " + start.ToString("HH:mm:ss") + " UTC - " + BandName(bandMhz).Replace(" ", "") + " - " + m + " ------" });
                }
                rowsAll.Add(r); n++;
                bool mine = r.ToMe || dx.Length >= 3 && (" " + r.Msg.Replace("<", "").Replace(">", "") + " ").Contains(" " + dx + " ");
                bool auto = false;
                if (mode == m) { if (m != MsMode.MSK144) auto = OnFreeTextLine(m, r.Msg); else if (r.ToMe && dx.Length >= 3) OnMessageFromDx(r.Msg); }
                if (mine || auto) rowsRx.Add(r);
                if (auto) dx = (txtDxCall.Text ?? "").Trim().ToUpperInvariant();   // può aver preso chi ha risposto al CQ
                if (panel != null) panel.AddMark(r.TSec, panel.Marks.Count + 1);
                if (yamsHost.IsVisible) { newWhileYams++; if (r.ToMe) toMeWhileYams = true; }
            }
            while (rowsAll.Count > 600) rowsAll.RemoveAt(0);
            while (rowsRx.Count > 300) rowsRx.RemoveAt(0);
            if (n > 0) { lstAll.ScrollIntoView(rowsAll[rowsAll.Count - 1]); if (rowsRx.Count > 0) lstRx.ScrollIntoView(rowsRx[rowsRx.Count - 1]); }
            UpdatePills();
            if (live) { if (n > 0) Stato("Tempo reale {0}: {1}", start.ToString("HH:mm:ss"), rowsAll[rowsAll.Count - 1].Msg); return; }
            var chi = (pick ? "Ping " : m + " ") + start.ToString("HH:mm:ss");
            var fatto = already > 0
                ? new Frase(n == 1 ? "{0}: {1} riga (altre {2} già in tempo reale) in {3} ms" : "{0}: {1} righe (altre {2} già in tempo reale) in {3} ms", chi, n, already, ms.ToString("F0"))
                : new Frase(n == 1 ? "{0}: {1} riga in {2} ms" : "{0}: {1} righe in {2} ms", chi, n, ms.ToString("F0"));
            StatoTesto(seqNote != null ? new Frase("{0} · {1}", seqNote, fatto) : fatto);
        }

        void Tick()
        {
            DateTime now = DateTime.UtcNow;
            lblClock.Text = now.ToString("HH:mm:ss");
            if (!wavMode)
            {
                List<SpecColumn> cols;
                lock (pendingCols) { cols = new List<SpecColumn>(pendingCols); pendingCols.Clear(); }
                foreach (var c in cols)
                {
                    if (c.Period != cur.Start)
                    {
                        // periodo nuovo: quello corrente passa sotto, «Periodo precedente»
                        if (cur.Start != DateTime.MinValue) { prev.CopyFrom(cur); titPrev = new Frase("Periodo precedente · {0}", prev.Start.ToString("HHmmss")); lblPrev.Text = titPrev.ToString(); }
                        cur.Clear(); cur.Start = c.Period;
                        titCur = new Frase("Periodo corrente · {0}", c.Period.ToString("HHmmss")); lblCur.Text = titCur.ToString();
                    }
                    cur.AddColumn(c);
                }
                if (cols.Count > 0) cur.Flush();
                double lv = audio != null && audio.Error == null ? rx.Level : 0;
                UpdateLevel(lv);
            }
            else lock (pendingCols) pendingCols.Clear();
            UpdatePeriodState(now);
        }

        void UpdateLevel(double db)
        {
            // 16 bit: 30 dB circa il fruscio, 60-70 dB a metà, 90 dB pieno
            double f = Math.Max(0, Math.Min(1, (db - 20) / 70));
            int lit = (int)Math.Round(f * 10);
            for (int i = 0; i < 10; i++) sCells[i].Background = i < lit ? (i >= 8 ? TxBrush : Brushes.White) : EdgeBrush;
            levelFill.Width = LevelWidth * f;
            lblAudio.Text = audio != null && audio.Error == null && !wavMode ? Lang.F("audio {0} dB", db.ToString("F0")) : wavMode ? Lang.T("file WAV") : Lang.T("audio spento");
        }

        // ------------------------------------------------------------------ periodo in corso: ricezione o trasmissione
        void UpdatePeriodState(DateTime now)
        {
            int per = Math.Max(1, rx.PeriodSec);
            int sec = (int)now.TimeOfDay.TotalSeconds;
            int idx = (sec / per) % 2 + 1;
            int left = per - sec % per;
            DateTime pStart = now.Date.AddSeconds(sec - sec % per);
            // --prova-tx: solo la grafica della trasmissione per le foto (nessun audio, nessun PTT)
            bool prova = Program.PingTxProva;
            if (prova && (now - openedAt).TotalSeconds > 2.5 && !rx.Busy) { txEnabled = true; idx = txFirst; }
            bool tx = txEnabled && idx == txFirst || tuning;
            lblTrx.Text = (tx ? "TX " : "RX ") + idx + "° · " + left + " s";
            trxFill.Width = TrxWidth * (per - left) / per;
            if (tx != txNow)
            {
                txNow = tx;
                trxBox.Background = tx ? TxBack : RxBrush; trxFill.Background = tx ? TxBrush : RxFill;
                frame.BorderBrush = tx ? TxBrush : LineBrush;
                lblTrx.Foreground = tx ? Brushes.White : new SolidColorBrush(Color.Parse("#BBF7D0"));
                lblFreq.Foreground = tx ? new SolidColorBrush(Color.Parse("#FF6B6B")) : ForeBrush;
                bStopTxTop.IsVisible = tx; rxInfo.IsVisible = !tx;   // a 1024 px la fascia non ha posto per tutti e due
                UpdatePills();
            }
            if (tuning && !this.tx.Busy) { tuning = false; UpdateTxButtons(); }
            if (txEnabled && idx == txFirst && pStart != lastTxPeriod)
            {
                lastTxPeriod = pStart;
                if (!prova)
                {
                    double wdMin = set.GetD("watchdog_min", 6);
                    if (tglWatchdog.IsChecked == true && (now - lastUserAction).TotalMinutes >= wdMin) { StopTx("Watchdog TX: nessuna azione da {0} minuti, «Abilita TX» spento", wdMin.ToString("0")); return; }
                    if (!StartTxPeriod(pStart, now)) return;
                }
                var row = new DecodeRow { Kind = RowKind.Tx, Line = string.Format(CultureInfo.InvariantCulture, "{0,-6} Tx        {1,5} & {2}", pStart.ToString("HHmmss"), (int)set.GetD("rx_hz", 1500), txBoxes[curStep].Text) };
                rowsRx.Add(row); lstRx.ScrollIntoView(row);
            }
        }

        // ------------------------------------------------------------------ trasmissione
        bool BandTxAllowed() => set.GetB("tx_" + bandMhz, Bands.TxDefault(bandMhz));
        bool NeedRig() => set.Get("ptt", "Vox") != "Vox" || set.GetB("cat", false);

        void ApplyTxSettings()
        {
            tx.Device = set.Get("audio_uscita", "predefinito");
            tx.PttDelayMs = (int)set.GetD("ptt_ritardo", 50);
            tx.Level = (sldTxLevel?.Value ?? set.GetD("tx_livello", 50)) / 100.0;
        }

        bool EnsureRig()
        {
            if (rig != null) return true;
            var r = Rig.FromConfig(set);
            if (!r.Open()) { StatoTesto(r.Error); return false; }
            rig = r; tx.Rig = rig;
            Stato(rig.UseCat ? "Radio: PTT {0}, CAT con rigctld" : "Radio: PTT {0}", rig.Ptt);
            SendCatFreq();
            return true;
        }

        void SendCatFreq()
        {
            var r = rig;
            if (r == null || !r.UseCat) return;
            double f = FreqFor(bandMhz, mode);
            if (f <= 0) return;
            Task.Run(() => { if (!r.SetFreq(f)) Dispatcher.UIThread.Post(() => StatoTesto(r.Error)); });
        }

        void UpdateTxButtons()
        {
            if (bTxEnable == null) return;
            bool ok = BandTxAllowed() && !Program.PingTxProva;
            bTxEnable.IsEnabled = ok || txEnabled; bTune.IsEnabled = ok;
            ToolTip.SetTip(bTxEnable, ok ? Lang.T("Trasmette il messaggio scelto (Tx1–Tx6) nel periodo TX scelto, finché non lo spegni. Non parte mai da solo.")
                                         : Lang.F("Trasmissione spenta su {0}: si accende in ☰ > Opzioni > Modi e frequenze", BandName(bandMhz)));
            if (txEnabled) { if (!bTxEnable.Classes.Contains("red")) bTxEnable.Classes.Add("red"); } else bTxEnable.Classes.Remove("red");
            if (tuning) { if (!bTune.Classes.Contains("red")) bTune.Classes.Add("red"); } else bTune.Classes.Remove("red");
        }

        void ToggleTxEnable()
        {
            lastUserAction = DateTime.UtcNow;
            if (txEnabled) { StopTx("«Abilita TX» spento"); return; }
            if (!BandTxAllowed()) { Stato("Trasmissione spenta su {0} (Opzioni > Modi e frequenze)", BandName(bandMhz)); return; }
            if (wavMode) { Stato("Stai guardando un file WAV: torna all'audio dal vivo (Monitor) per trasmettere"); return; }
            if (!EnsureRig()) return;
            if (tuning) { tx.Stop(); tuning = false; }
            txEnabled = true; lastTxPeriod = DateTime.MinValue;
            Stato("TX abilitata: si trasmette nel {0}° periodo", txFirst);
            UpdateTxButtons();
        }

        /// <summary>Ferma la trasmissione in corso e spegne «Abilita TX» (e il tono di accordo).</summary>
        void StopTx(string why, params object[] valori)
        {
            txEnabled = false; tuning = false;
            try { tx.Stop(); } catch { }
            if (why != null) Stato(why, valori);
            UpdateTxButtons();
        }

        void ToggleTune()
        {
            lastUserAction = DateTime.UtcNow;
            if (tuning) { tx.Stop(); tuning = false; UpdateTxButtons(); return; }
            if (txEnabled || tx.Busy) { Stato("Prima ferma la trasmissione (Ferma TX)"); return; }
            if (!BandTxAllowed() || !EnsureRig()) return;
            var w = YAPING.Dsp.Tx.MsTxGen.Tune(set.GetD("rx_hz", 1500), Audio.AudioOutput.Rate, 30);
            tuning = tx.Send(w, Lang.T("tono di accordo"));
            UpdateTxButtons();
        }

        /// <summary>Inizio di un periodo TX: genera il messaggio scelto e lo manda fino alla fine del periodo.</summary>
        bool StartTxPeriod(DateTime pStart, DateTime now)
        {
            if (!EnsureRig()) { StopTx(null); return false; }
            if (tx.Busy) return true;   // trasmissione precedente ancora in chiusura
            string msg = (txBoxes[curStep].Text ?? "").Trim().ToUpperInvariant();
            if (msg == "") { StopTx("Tx{0} è vuoto: scrivi il corrispondente (o il tuo nominativo in Opzioni > Stazione)", curStep + 1); return false; }
            // tempi di MSHV: audio 0,25 s dopo l'inizio del periodo, fine 0,37 s prima del cambio; il PTT si accende all'inizio
            var o = new YAPING.Dsp.Tx.MsTxOptions { MskShort = chkSh.IsChecked == true, MyCall = set.Get("mio_nominativo", "").ToUpperInvariant(), HisCall = (txtDxCall.Text ?? "").Trim().ToUpperInvariant(), StartDelaySec = 0, StopBeforeEndSec = 0 };
            int rate = Audio.AudioOutput.Rate;
            float[] w = YAPING.Dsp.Tx.MsTxGen.Generate(mode, IscatSub(), msg, rate, set.GetD("rx_hz", 1500), rx.PeriodSec, o, out string err);
            if (w == null) { StopTx("Messaggio non trasmissibile in {0}: {1}", mode, err == null ? msg : ErroreTx(err)); return false; }
            DateTime audioStart = pStart.AddSeconds(0.25), stopAt = pStart.AddSeconds(rx.PeriodSec - 0.37);
            DateTime earliest = now.AddMilliseconds(tx.PttDelayMs);
            double pre = Math.Max(0, (audioStart - earliest).TotalSeconds);        // silenzio prima del segnale
            double len = (stopAt - (earliest > audioStart ? earliest : audioStart)).TotalSeconds;
            if (len < 1) { Stato("Periodo TX quasi finito: si trasmette dal prossimo"); return false; }
            int npre = (int)(pre * rate), nsig = Math.Min(w.Length, (int)(len * rate));
            if (tx.WavOut != null) npre += (int)(((now - pStart).TotalSeconds + tx.PttDelayMs / 1000.0) * rate);   // prova su file: il file parte dall'inizio del periodo, come lo vede chi riceve
            var outw = new float[npre + nsig];
            Array.Copy(w, 0, outw, npre, nsig);
            w = outw;
            rx.SkipDecode = pStart;   // il periodo in cui si trasmette non si decodifica
            if (!tx.Send(w, msg)) return false;
            return true;
        }

        // il generatore (src/Dsp/Tx) scrive gli errori in italiano: qui diventano la chiave della traduzione
        static Frase ErroreTx(string err)
        {
            string[] p = YAPING.Dsp.Tx.MsTxGen.NonUguale.Split(new[] { "{0}" }, StringSplitOptions.None);
            return err.StartsWith(p[0]) && err.EndsWith(p[1]) ? new Frase(YAPING.Dsp.Tx.MsTxGen.NonUguale, err.Substring(p[0].Length, err.Length - p[0].Length - p[1].Length)) : new Frase(err);
        }

        // Auto Seq: dal messaggio del corrispondente rivolto a me si passa al passo successivo (mai indietro)
        void OnMessageFromDx(string msg)
        {
            lastUserAction = DateTime.UtcNow;   // un QSO in corso non fa scattare il watchdog
            string[] w = msg.Replace("<", "").Replace(">", "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int next = -1;
            foreach (string x in w)
            {
                if (x == "73") next = Math.Max(next, 5);
                else if (x == "RR73" || x == "RRR" || x == "RRRR") next = Math.Max(next, 4);
                else if (System.Text.RegularExpressions.Regex.IsMatch(x, @"^R[+-]?\d\d$")) { next = Math.Max(next, 3); lastRcvdReport = x.Substring(1); }
                else if (System.Text.RegularExpressions.Regex.IsMatch(x, @"^[+-]?\d\d$")) { next = Math.Max(next, 2); lastRcvdReport = x; }
                else if (x.Length == 4 && char.IsLetter(x[0]) && char.IsLetter(x[1]) && char.IsDigit(x[2]) && char.IsDigit(x[3])) next = Math.Max(next, 1);
            }
            if (next < 0 || tglAutoSeq.IsChecked != true) return;
            // ricevuto: locatore -> mando il rapporto (Tx2); rapporto -> R+rapporto (Tx3); R+rapporto -> RR73/RRR (Tx4); RR73/RRR -> 73 (Tx5); 73 -> fine
            int step = next == 1 ? 1 : next == 2 ? 2 : next == 3 ? 3 : 4;
            if (next == 5) { if (curStep >= 3) { Stato("73 ricevuto: QSO finito, scrivilo nel log"); if (curStep == 4 && txEnabled) StopTx("73 ricevuto: QSO finito, «Abilita TX» spento"); } return; }
            if (step > curStep) { SelectStep(step); Stato("Auto Seq: ora Tx{0}", step + 1); }
        }

        // Auto Seq dei modi a testo libero (FSK441, JTMS, ISCAT, JT6M): prima le parole esatte (regole di NBMODES), poi, se
        // il testo è rovinato, la rete neurale. true = la riga riguarda il QSO anche se non porta i nominativi interi
        Frase seqNote;   // che cosa ha fatto Auto Seq: resta scritto dopo il conteggio delle righe
        bool OnFreeTextLine(MsMode m, string msg)
        {
            if (tglAutoSeq.IsChecked != true) return false;
            string me = set.Get("mio_nominativo", "").ToUpperInvariant(), dx = (txtDxCall.Text ?? "").Trim().ToUpperInvariant();
            if (me.Length < 3) return false;
            int cur = curStep + 1;
            if (cur < 6 && dx.Length < 3) return false;
            var s = MsSeq.Decide(cur, msg, me, cur == 6 ? "" : dx, macros.Kind, m);
            if (!s.Any) { if (s.Why != "") seqNote = new Frase("Auto Seq: {0}", new Frase(s.Why, s.WhyArgs)); return false; }
            lastUserAction = DateTime.UtcNow;   // un QSO in corso non fa scattare il watchdog
            if (s.HisCall != "" && !MsSeq.SameCall(s.HisCall, dx)) { txtDxCall.Text = s.HisCall; txtDxGrid.Text = ""; lastRcvdReport = ""; OnDxChanged(); }
            if (s.ReportRcvd != "") lastRcvdReport = s.ReportRcvd;
            if (s.Ntx != 0) SelectStep(s.Ntx - 1);
            var why = new Frase(s.Why, s.WhyArgs);
            if (s.FromNet) why = new Frase("{0} (rete neurale)", why);
            if (s.StopTx) { if (txEnabled) StopTx(null); } else why = new Frase("{0}, ora Tx{1}", why, s.Ntx);
            if (s.QsoDone) why = new Frase("{0}. QSO completo: scrivilo nel log", why);
            seqNote = new Frase("Auto Seq: {0}", why);
            return true;
        }

        void LogQso()
        {
            string call = (txtDxCall.Text ?? "").Trim().ToUpperInvariant();
            if (call.Length < 3) { Stato("Log: manca il nominativo del corrispondente"); return; }
            string grid = (txtDxGrid.Text ?? "").Trim().ToUpperInvariant();
            DateTime t = DateTime.UtcNow;
            string band = bandMhz switch { 28 => "10m", 40 => "8m", 50 => "6m", 70 => "4m", 144 => "2m", 222 => "1.25m", 432 => "70cm", _ => "" };
            string sent = sentReport != "" ? sentReport : (txtReport.Text ?? "").Trim();   // quello mandato con le macro
            bool contest = mode != MsMode.MSK144 && macros.Kind == MacroKind.Contest;
            string F(string k, string v) => string.IsNullOrEmpty(v) ? "" : "<" + k + ":" + System.Text.Encoding.UTF8.GetByteCount(v) + ">" + v + " ";
            string rec = F("CALL", call) + F("GRIDSQUARE", grid) + F("MODE", mode.ToString()) + F("BAND", band)
                       + F("FREQ", FreqFor(bandMhz, mode).ToString("0.000###", CultureInfo.InvariantCulture)) + F("QSO_DATE", t.ToString("yyyyMMdd")) + F("TIME_ON", t.ToString("HHmmss"))
                       + F("RST_SENT", sent) + F("RST_RCVD", lastRcvdReport) + (contest ? F("STX", macros.Serial.ToString()) : "") + F("PROP_MODE", "MS")
                       + F("STATION_CALLSIGN", set.Get("mio_nominativo", "").ToUpperInvariant()) + F("MY_GRIDSQUARE", MyGrid()) + "<EOR>\n";
            try
            {
                string path = Path.Combine(dataDir, "ya-ping_log.adi");
                if (!File.Exists(path)) File.WriteAllText(path, "YA-PING log\n<ADIF_VER:5>3.1.4 <PROGRAMID:7>YA-PING <EOH>\n");
                File.AppendAllText(path, rec);
                Stato("Log: {0} {1} {2} scritto in {3}", call, mode, band, path);
                if (contest) { set.Set("macro_numero", Math.Min(999, macros.Serial + 1).ToString()); MakeTxMessages(); }   // numero progressivo del prossimo QSO
            }
            catch (Exception ex) { StatoTesto("Log: " + ex.Message); }
        }

        // ------------------------------------------------------------------ opzioni
        async Task OpenOptions(string pagina = null)
        {
            var w = new OptionsWindow(set, Resources, pagina);
            await w.ShowDialog(this);
            if (w.Changed)
            {
                SaveSettings();
                ApplyBandMode(false);
                ShowDxInfo();
                if (w.AudioChanged && !wavMode) StartAudio();
                if (w.RigChanged) { StopTx(null); rig?.Close(); rig = null; if (NeedRig()) EnsureRig(); }
                ApplyTxSettings();
            }
        }

        void SaveSettings()
        {
            try { set.Set("tx_periodo", txFirst); set.Save(); } catch { }
        }

        // ------------------------------------------------------------------ prova di HOT, Cancella e rotore (finto, su 127.0.0.1)
        public async Task<int> ProvaRotore(int porta)
        {
            int bad = 0;
            void Ok(bool c, string s) { if (!c) bad++; Console.WriteLine((c ? "ok   " : "NO   ") + s); }
            using var finto = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, porta));
            async Task<string> Arriva() { for (int i = 0; i < 20; i++) { if (finto.Available > 0) return System.Text.Encoding.ASCII.GetString((await finto.ReceiveAsync()).Buffer); await Task.Delay(25); } return ""; }
            void Clic(Button b) => b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            set.Set("mio_locatore", "JN70CN"); set.Set("rotore_host", "127.0.0.1"); set.Set("rotore_porta", porta);
            void Dx() { txtDxCall.Text = "DM5KM"; txtDxGrid.Text = "JO43"; OnDxChanged(true); }
            Dx();
            set.Set("rotore", ""); Clic(aimButtons[1]);
            Ok(await Arriva() == "" && aim == Aim.HotA, "rotore «Nessuno»: scelta segnata, niente inviato");
            set.Set("rotore_conferma", false);
            foreach (string prog in new[] { "yarot", "pst" })
                for (int i = 0; i < 3; i++)
                {
                    set.Set("rotore", prog); Clic(aimButtons[i]);
                    string r = await Arriva(); await Task.Delay(50);
                    Ok(r == RotorLink.Message(hot.Az((Aim)i)) && aim == (Aim)i && aimButtons[i].IsChecked == true && aimButtons.Count(x => x.IsChecked == true) == 1, prog + " " + aimButtons[i].Content + ": " + r);
                }
            set.Set("rotore_conferma", true);
            foreach (bool si in new[] { false, true })
            {
                Clic(aimButtons[1]); await Task.Delay(400);
                var d = OwnedWindows.FirstOrDefault();
                var bt = d == null ? null : Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(d).OfType<Button>().FirstOrDefault(x => (x.Content as string) == (si ? "OK" : Lang.T("Annulla")));
                bool prima = finto.Available == 0;
                if (bt != null) Clic(bt);
                string r = await Arriva();
                Ok(bt != null && prima && (si ? r == RotorLink.Message(hot.Az(Aim.HotA)) : r == ""), "conferma, " + (si ? "OK: inviato" : "Annulla: niente inviato"));
            }
            set.Set("rotore_conferma", false);
            tuning = true; Clic(aimButtons[2]); tuning = false;   // tutto prima del prossimo giro: qui non si trasmette
            Ok(await Arriva() == "", "in trasmissione: niente inviato");
            txtDxCall.Text = "OH5K"; txtDxGrid.Text = "KP20"; OnDxChanged();
            Ok(await Arriva() == "" && aim == Aim.None, "cambio di corrispondente: niente inviato, scelta tolta");
            lastRcvdReport = "27"; SelectStep(2); txEnabled = true; ClearDx(0);
            Ok(!txEnabled && txtDxCall.Text == "" && txtDxGrid.Text == "" && lastRcvdReport == "" && curStep == 0 && hot == null && aimButtons.All(x => !x.IsEnabled) && set.Get("dx_nominativo", "x") == "", "Cancella: dati vuoti, Tx1, «Abilita TX» spento");
            Ok(await Arriva() == "", "Cancella: niente inviato al rotore");
            Dx(); Clic(aimButtons[1]); await Arriva(); await Task.Delay(100);   // per la foto
            Console.WriteLine(bad == 0 ? "prova rotore: tutto giusto" : "prova rotore: " + bad + " errori");
            return bad == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ foto per le prove (anche in CI)
        public async Task SaveShot(string file, Window w = null)
        {
            w ??= this;
            await Task.Delay(300);
            var px = new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height);
            using var bmp = new RenderTargetBitmap(px, new Vector(96, 96));
            bmp.Render(w);
            bmp.Save(file);
        }

        // per --prova-lingue (ProvaLingue.cs)
        public OptionsWindow ApriOpzioni(string pagina) => new OptionsWindow(set, Resources, pagina);
        public void MostraMshv() => ShowMshv();

        /// <summary>Foto di una pagina delle Opzioni (--opzioni Macro --foto-ping file.png).</summary>
        public async Task SaveOptionsShot(string pagina, string file)
        {
            var w = new OptionsWindow(set, Resources, pagina);
            w.Show(this);
            await SaveShot(file, w);
            w.Close();
        }
    }
}
