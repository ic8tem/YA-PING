// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - avvio (Windows, Linux, Mac)
using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;

namespace YAMS
{
    internal static class Program
    {
        public static string ScreenshotDir, ScreenshotDx, ScreenshotLang;
        public static string ScreenshotTheme;     // --tema <chiave>: schema di colori per le fotografie (chiaro, scuro, nero, pastello-..., scia)
        public static double ScreenshotHours;
        public static string ProvaLingue; public static bool LinguaSegnata;   // --prova-lingue <cartella> [--segna] (src/Ping/ProvaLingue.cs)
        public static double ScreenshotFontPct;
        // YA-PING: --wav <file> [--modo MSK144] decodifica un WAV all'avvio; --foto-ping <file.png> [--secondi N] salva la foto della
        // finestra A e chiude (prove su schermi piccoli, anche in CI); --decodifica <modo> <wav...> stampa le righe senza finestra
        public static string PingVista;   // --vista yams: foto con la grafica di YA-MS davanti
        public static string PingOpzioni; // --opzioni Macro (con --foto-ping): foto della pagina delle Opzioni
        public static int ProvaRotore;   // --prova-rotore PORTA (con --foto-ping): HOT, Cancella e comandi verso un finto rotore interno, solo su 127.0.0.1
        public static bool PingTxProva;
        public static string TxWav;      // --prova-trasmissione file.wav: tutto il giro della trasmissione, ma il suono va nel file (PTT VOX)   // --prova-tx: solo la grafica della trasmissione (niente audio, niente PTT)
        public static string PingWav, PingMode, PingShot; public static double PingShotSec = 6;   // --carattere N: scala del carattere in % per le fotografie (0 = invariata)

        [STAThread]
        public static void Main(string[] args)
        {
            LinguaSegnata = Array.IndexOf(args, "--segna") >= 0;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--prova-tx") PingTxProva = true;
                if (args[i] == "--prova-trasmissione" && i + 1 < args.Length) TxWav = args[i + 1];
                if (args[i] == "--vista" && i + 1 < args.Length) PingVista = args[i + 1];
                if (args[i] == "--wav") PingWav = args[i + 1];
                if (args[i] == "--prova-hot" && int.TryParse(args[i + 1], out int ph)) Environment.Exit(YAPING.RotorLink.Prova(ph));
                if (args[i] == "--prova-rotore") int.TryParse(args[i + 1], out ProvaRotore);
                if (args[i] == "--prova-lingue") ProvaLingue = args[i + 1];
                if (args[i] == "--opzioni") PingOpzioni = args[i + 1];
                if (args[i] == "--modo") PingMode = args[i + 1];
                if (args[i] == "--foto-ping") PingShot = args[i + 1];
                if (args[i] == "--secondi") double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out PingShotSec);
                if (args[i] == "--decodifica") { Environment.Exit(YAPING.ConsoleDecode.Run(args, i + 1)); }
                if (args[i] == "--screenshot") ScreenshotDir = args[i + 1];
                if (args[i] == "--dx") ScreenshotDx = args[i + 1];
                if (args[i] == "--lingua") ScreenshotLang = args[i + 1];
                if (args[i] == "--tema") ScreenshotTheme = args[i + 1];
                if (args[i] == "--ore") double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ScreenshotHours);
                if (args[i] == "--carattere") double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ScreenshotFontPct);
            }
            // prova senza finestra: le tratte di DJ5HG (MS-Geometrie 2004, Bild 8 e 9), Quadrantidi del 4 gennaio
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--prova-dj5hg") { ProvaDj5hg(); return; }
                if (args[i] == "--prova-stili") { ProvaStili(); return; }
                if (args[i] == "--confronto-brams") { ConfrontoBrams(); return; }
                if (args[i] == "--prova-prestazioni") { ProvaPrestazioni.Run(); return; }
                if (args[i] == "--indici-tratte" && i + 3 < args.Length) { IndiciTratte(args[i + 1], args[i + 2], args[i + 3]); return; }
            }
            // prova senza finestra della fonte PSKReporter MQTT (controllo automatico): --prova-mqtt <secondi>
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--prova-mqtt")
                {
                    int sec; int.TryParse(args[i + 1], out sec);
                    int n = 0;
                    PskMqtt.SpotReceived += (sp, line) => { n++; if (n <= 30) Console.WriteLine(sp.Line); };
                    PskMqtt.Connect();
                    DateTime end = DateTime.UtcNow.AddSeconds(Math.Max(5, sec));
                    while (DateTime.UtcNow < end) System.Threading.Thread.Sleep(1000);
                    Console.WriteLine("stato: " + string.Format(PskMqtt.StateKey, PskMqtt.StateArg) + " - messaggi " + PskMqtt.Messages + ", spot letti " + n);
                    PskMqtt.Disconnect();
                    return;
                }
            // una sola copia del programma (non per le fotografie automatiche)
            if (ScreenshotDir == null && PingShot == null && ProvaLingue == null && !Istanza.Prima()) return;
            try
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(AppPaths.DataDir, "errore_avvio.txt"), ex.ToString()); } catch { }
                throw;
            }
        }

        // Indici della tratta per un elenco di coppie di locator (verifica con gli spot reali, es. HamSCI MSQP):
        //   --indici-tratte <coppie.txt> <inizio UTC aaaa-mm-ggThh> <ore>
        // coppie.txt: "LOC1 LOC2" per riga. Scrive su stdout CSV: loc1;loc2;km;ora;I_beta;I_senzabeta;I_dh9gcd
        // I = somma di ZHR x efficienza / 100 degli sciami attivi a meta' ora (come la riga Sigma della tabella 24 h);
        // I_dh9gcd = stessa somma con la formula di DH9GCD vista da LOC1. Quota 90 km, lobo come diagramma a 0 gradi.
        static void IndiciTratte(string file, string start, string hoursText)
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            Catalog.Load(AppPaths.DataDir);
            DateTime t0 = DateTime.SpecifyKind(DateTime.ParseExact(start, "yyyy-MM-ddTHH", ci), DateTimeKind.Utc);
            int nh = int.Parse(hoursText, ci);
            PathModel.HotSpotAuto = true; PathModel.TrailLength = false; PathModel.LobePattern = true; PathModel.VerticalHpbwDeg = 40;
            // radianti e ZHR per ogni ora (comuni a tutte le tratte)
            List<Shower>[] act = new List<Shower>[nh]; List<Vec3>[] dir = new List<Vec3>[nh]; List<double>[] zz = new List<double>[nh];
            for (int h = 0; h < nh; h++)
            {
                DateTime u = t0.AddHours(h + 0.5);
                double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd);
                act[h] = new List<Shower>(); dir[h] = new List<Vec3>(); zz[h] = new List<double>();
                foreach (Shower sh in Catalog.Showers)
                {
                    if (!sh.IsActive(u)) continue;
                    double z = sh.ZhrAt(lam, u), ra, dec; sh.RadiantAt(lam, u, out ra, out dec);
                    if (z < 0.5) continue;
                    act[h].Add(sh); dir[h].Add(Astro.RaDecToEcef(ra, dec, jd)); zz[h].Add(z);
                }
            }
            Console.WriteLine("loc1;loc2;km;ora;I_beta;I_senzabeta;I_dh9gcd");
            foreach (string line in File.ReadAllLines(file))
            {
                string[] p = line.Split(new[] { ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                LatLon a, b;
                if (!Astro.TryLocator(p[0], out a) || !Astro.TryLocator(p[1], out b)) continue;
                double[] ib = new double[nh], ino = new double[nh], idh = new double[nh];
                double km = 0; bool ok = true;
                foreach (bool beta in new[] { true, false })
                {
                    PathModel.BetaFactor = beta;
                    PathModel m = PathModel.Build(a, 0, b, 0, 90, 0);
                    if (!m.Valid) { ok = false; break; }
                    km = m.DistKm;
                    for (int h = 0; h < nh; h++)
                    {
                        double s = 0, sd = 0;
                        for (int k = 0; k < dir[h].Count; k++)
                        {
                            double lf; s += zz[h][k] * m.Efficiency(dir[h][k], out lf) / 100.0;
                            if (beta)
                            {
                                double az, el; Astro.AltAz(a, dir[h][k], out az, out el);
                                sd += zz[h][k] * MainWindow.Dh9gcdPercent(az, el, m.BearingHomeToDx) / 100.0;
                            }
                        }
                        if (beta) { ib[h] = s; idh[h] = sd; } else ino[h] = s;
                    }
                }
                if (!ok) continue;
                for (int h = 0; h < nh; h++)
                    Console.WriteLine(string.Format(ci, "{0};{1};{2:F0};{3};{4:F3};{5:F3};{6:F3}", p[0], p[1], km, h, ib[h], ino[h], idh[h]));
            }
        }

        // Confronto degli stili di previsione (1.8.32) su alcune tratte da Capri, al massimo di tre sciami, a 50, 144 e 432 MHz.
        // Per ogni configurazione: ora migliore e efficienza massima, ore sopra il 10 %, prima ora sopra l'1 %, dB rispetto a DJ5HG.
        static void ProvaStili()
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            Catalog.Load(AppPaths.DataDir);
            string[][] tr = { new[] { "JN70CN", "JN58SD", "Capri-Monaco" }, new[] { "JN70CN", "JO76QP", "Capri-Stettino" },
                              new[] { "JN70CN", "KN04FR", "Capri-Bucarest" }, new[] { "JN70CN", "IN80DK", "Capri-Madrid" } };
            string[][] sh = { new[] { "GEM", "2026-12-14" }, new[] { "PER", "2026-08-12" }, new[] { "QUA", "2027-01-04" } };
            string[] cfgs = { "come 1.8.31", "prudente", "aggressiva", "prudente+massa", "aggr-senza-scie", "aggr-senza-orizzonte", "aggr-senza-durata", "aggr-senza-raggio" };
            PathModel.HotSpotAuto = true; PathModel.LobePattern = true; PathModel.VerticalHpbwDeg = 40; PathModel.BetaFactor = true;
            MsGeometry.RadarHeightKm = 90;
            Console.WriteLine("tratta;km;sciame;MHz;stile;ora_migliore;eff_max;ore_sopra_10;prima_ora_sopra_1;dB_DJ5HG");
            foreach (string[] t in tr)
            foreach (string[] q in sh)
            foreach (double f in new[] { 50.0, 144.0, 432.0 })
            foreach (string c in cfgs)
            {
                LatLon a, b; Astro.TryLocator(t[0], out a); Astro.TryLocator(t[1], out b);
                Shower s = Catalog.Showers.Find(x => x.Code == q[0]);
                if (s == null) continue;
                bool agg = c.StartsWith("aggr");
                PathModel.FreqMHz = f;
                PathModel.TrailLength = agg && c != "aggr-senza-scie"; PathModel.GrazingDuration = agg && c != "aggr-senza-durata"; PathModel.BelowHorizon = agg && c != "aggr-senza-orizzonte";
                MsGeometry.InitialRadiusFactor = c == "come 1.8.31" ? 0 : agg && c != "aggr-senza-raggio" ? 1 : 2;
                PathModel.MassExponent = c == "prudente+massa" ? Math.Max(0.3, Math.Min(2, 2.5 * Math.Log10(s.PopIndex))) : 1;
                PathModel m = PathModel.Build(a, 0, b, 0, 90, 0);
                if (!m.Valid) { Console.WriteLine(t[2] + ";;" + q[0] + ";" + f + ";" + c + ";non valida"); continue; }
                DateTime d0 = DateTime.SpecifyKind(DateTime.ParseExact(q[1], "yyyy-MM-dd", ci), DateTimeKind.Utc);
                double best = -1, bestDb = double.NaN; int bh = -1, n10 = 0, first = -1;
                for (int h = 0; h < 24; h++)
                {
                    DateTime u = d0.AddHours(h + 0.5);
                    double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd), ra, dec;
                    s.RadiantAt(lam, u, out ra, out dec);
                    Vec3 v = Astro.RaDecToEcef(ra, dec, jd);
                    double lf, e = m.Efficiency(v, out lf);
                    if (e > best) { best = e; bh = h; bestDb = m.AbsoluteDb(v); }
                    if (e >= 10) n10++;
                    if (e >= 1 && first < 0) first = h;
                }
                Console.WriteLine(string.Format(ci, "{0};{1:F0};{2};{3:F0};{4};{5:00};{6:F1};{7};{8};{9:F1}", t[2], m.DistKm, q[0], f, c, bh, best, n10, first, bestDb));
            }
        }

        static void ProvaDj5hg()
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            Catalog.Load(AppPaths.DataDir);
            Shower qua = Catalog.Showers.Find(x => x.Code == "QUA");
            string[][] tr = { new[] { "JO43XN", "JN11CJ", "Amburgo-Barcellona" }, new[] { "JO43XN", "KN12PQ", "Amburgo-Sofia" },
                              new[] { "JO43XN", "KO85TS", "Amburgo-Mosca" }, new[] { "JO43XN", "JP88RK", "Amburgo-Narvik" },
                              new[] { "JN58SD", "KO85TS", "Monaco-Mosca" }, new[] { "JN58SD", "JP53EK", "Monaco-Trondheim" } };
            foreach (bool beta in new[] { true, false })
            foreach (double layer in new[] { 89.5, 102.0 })
                foreach (bool trail in new[] { false, true })
                {
                    PathModel.TrailLength = trail; PathModel.HotSpotAuto = true; PathModel.BetaFactor = beta;
                    Console.WriteLine();
                    Console.WriteLine("=== quota " + layer.ToString("F1", ci) + " km, lunghezza delle scie " + (trail ? "accesa" : "spenta") + ", angolo beta " + (beta ? "acceso" : "spento"));
                    foreach (string[] t in tr)
                    {
                        LatLon a, b; Astro.TryLocator(t[0], out a); Astro.TryLocator(t[1], out b);
                        PathModel m = PathModel.Build(a, 0, b, 0, layer, 0);
                        Console.WriteLine("--- " + t[2] + "  " + m.DistKm.ToString("F0", ci) + " km, az " + m.BearingHomeToDx.ToString("F0", ci) +
                                          ", hot spot a " + m.HotOffsetKm.ToString("F0", ci) + " km (scarto AMS " + PathModel.AmsOffsetDeg(m.DistKm).ToString("F1", ci) + ")" + (m.Valid ? "" : " NON VALIDA " + m.Message));
                        if (!m.Valid) continue;
                        Console.WriteLine("UTC   az/el rad.   eff%   dB(rel)  dB(DJ5HG)  QTF");
                        for (int h = 0; h < 24; h++)
                        {
                            DateTime u = new DateTime(2027, 1, 4, h, 0, 0, DateTimeKind.Utc);
                            double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd), ra, dec;
                            qua.RadiantAt(lam, u, out ra, out dec);
                            Vec3 v = Astro.RaDecToEcef(ra, dec, jd);
                            double az, el, lf; Astro.AltAz(m.Mid, v, out az, out el);
                            double e = m.Efficiency(v, out lf);
                            double db = m.AbsoluteDb(v), q = m.WeightedBearingFromHome(v);
                            Console.WriteLine(string.Format(ci, "{0:00}   {1,3:F0}/{2,3:F0}   {3,5:F1}   {4,6}   {5,6}   {6}", h, az, el, e,
                                e > 0 ? (10 * Math.Log10(e / 100)).ToString("F1", ci) : "-inf",
                                double.IsInfinity(db) || double.IsNaN(db) ? "-inf" : db.ToString("F1", ci), double.IsNaN(q) ? "-" : q.ToString("F0", ci)));
                        }
                    }
                }
            PathModel.BetaFactor = false;
            // attenuazione al punto medio: beta 0/90 gradi e raggio iniziale (ITU-R P.843), q = 1e14 e/m
            Console.WriteLine();
            Console.WriteLine("=== attenuazione al punto medio (q = 1e14 e/m)");
            Console.WriteLine("dist   quota   f MHz   phi    L(b=0)  L(b=90)  r0 m (quota ITU)  a1 dB");
            LatLon o = new LatLon(50, 10);
            foreach (double d in new[] { 600.0, 1000, 1400, 1800, 2100 })
                foreach (double layer in new[] { 89.5, 102.0 })
                    foreach (double f in new[] { 50.0, 144, 432 })
                    {
                        LatLon x = Astro.Destination(o, 90, d), mid = Astro.Destination(o, 90, d / 2);
                        PathModel pm = PathModel.Build(o, 0, x, 0, layer, 0);
                        double phi = pm.HalfScatterAngleDeg(mid);
                        double l0 = MsGeometry.PathLossDb(o, 0, x, 0, mid, layer, f, 1e14, 0, true), l90 = MsGeometry.PathLossDb(o, 0, x, 0, mid, layer, f, 1e14, 90, true);
                        Console.WriteLine(string.Format(ci, "{0,5:F0}  {1,5:F1}  {2,5:F0}  {3,5:F1}  {4,7:F1}  {5,7:F1}  {6,4:F2}  {7,5:F1}", d, layer, f, phi, l0, l90,
                            MsGeometry.InitialRadiusM(MsGeometry.ItuMeanHeightKm(f)), MsGeometry.InitialRadiusLossDb(MsGeometry.ItuMeanHeightKm(f), f, phi)));
                    }
            Console.WriteLine();
            Console.WriteLine("=== quota minima delle scie per la tratta (stazioni a livello del mare)");
            foreach (double d in new[] { 1800.0, 2000, 2100, 2124, 2200, 2300, 2500 })
                Console.WriteLine(string.Format(ci, "{0,5:F0} km: {1,6:F1} km  (elev. al punto medio con scie a 90 km: {2:F2} gradi)", d, MsGeometry.MinLayerForPathKm(d, 0), MsGeometry.ElevationArticle(d / 2, 90, 0)));
            PathModel.BetaFactor = false;
        }

        // confronto con i rilevamenti BRAMS ricevuti a Sonneberg (radiofaro di Dourbes, 49,97 MHz; maxbundscherer/meteor-scatter-v2):
        // per ogni ora dal 12 al 28/08/2026 efficienza e ZHR delle Perseidi e somma eff x ZHR degli sciami attivi
        static void ConfrontoBrams()
        {
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            Catalog.Load(AppPaths.DataDir);
            LatLon tx = new LatLon(50.097, 4.588), rx = new LatLon(50.379, 11.190);
            Console.WriteLine("# tratta Dourbes-Sonneberg; colonne: utc;quota;beta;scie;dist;effPER;zhrPER;elPER;somma_eff_zhr;effANT;zhrANT");
            foreach (double layer in new[] { 95.0, 102.0 })
            foreach (bool beta in new[] { true, false })
            foreach (bool trail in new[] { false, true })
            {
                PathModel.BetaFactor = beta; PathModel.TrailLength = trail; PathModel.HotSpotAuto = true;
                PathModel m = PathModel.Build(tx, 0.2, rx, 0.6, layer, 0);
                if (!m.Valid) { Console.WriteLine("# NON VALIDA " + m.Message); continue; }
                for (DateTime u = new DateTime(2026, 8, 12, 0, 30, 0, DateTimeKind.Utc); u < new DateTime(2026, 8, 29); u = u.AddHours(1))
                {
                    double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd), sum = 0, eP = 0, zP = 0, elP = -90, eA = 0, zA = 0;
                    foreach (Shower sh in Catalog.Showers)
                    {
                        if (!sh.IsActive(u)) continue;
                        double z = sh.ZhrAt(lam, u), ra, dec; sh.RadiantAt(lam, u, out ra, out dec);
                        Vec3 v = Astro.RaDecToEcef(ra, dec, jd);
                        double lf, e = m.Efficiency(v, out lf);
                        sum += e / 100 * z;
                        if (sh.Code == "PER") { eP = e; zP = z; double az; Astro.AltAz(m.Mid, v, out az, out elP); }
                        if (sh.IsAntihelion) { eA = e; zA = z; }
                    }
                    Console.WriteLine(string.Format(ci, "{0:yyyy-MM-ddTHH:mm};{1:F0};{2};{3};{4:F0};{5:F2};{6:F2};{7:F1};{8:F3};{9:F2};{10:F2}",
                        u, layer, beta ? 1 : 0, trail ? 1 : 0, m.DistKm, eP, zP, elP, sum, eA, zA));
                }
            }
            PathModel.BetaFactor = true; PathModel.TrailLength = false;
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        }
    }
}
