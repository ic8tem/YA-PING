// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace YAMS
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                // lingua dell'interfaccia (chiave "lingua" di config.ini) prima di costruire la finestra
                Config cfg = null;
                try { cfg = new Config(System.IO.Path.Combine(AppPaths.DataDir, "config.ini")); } catch { }
                try { Lang.Init(Program.ScreenshotLang ?? (cfg != null ? cfg.Get("lingua", "") : "")); } catch { }
                // schema di colori (chiave "tema" di config.ini, oppure --tema per le fotografie) prima di costruire la finestra
                // i colori della Vista MSHV una volta sola anche per la grafica di YA-MS; poi vale la scelta in Impostazioni > Aspetto
                try { if (cfg != null && Program.ScreenshotTheme == null && cfg.Get("tema_mshv", "") == "") { cfg.Set("tema", "mshv"); cfg.Set("tema_mshv", "1"); cfg.Save(); } } catch { }
                try { Tema.Imposta(Tema.DaChiave(Program.ScreenshotTheme ?? (cfg != null ? cfg.Get("tema", "chiaro") : "chiaro"))); } catch { }
                if (Program.ScreenshotDir != null)
                {
                    MainWindow w = new MainWindow();
                    desktop.MainWindow = w;
                    w.Opened += async (s, e) => await w.RunScreenshots(Program.ScreenshotDir, Program.ScreenshotDx, Program.ScreenshotHours);
                }
                else if (Program.PingShot != null || Program.PingWav != null || Program.ProvaLingue != null)
                {
                    // YA-PING: prova senza schermata di avvio (WAV e/o foto della finestra)
                    YAPING.MshvWindow w = new YAPING.MshvWindow();
                    desktop.MainWindow = w;
                    w.Opened += async (s, e) =>
                    {
                        if (Program.PingMode != null) w.SetMode(Program.PingMode);
                        if (Program.PingWav != null) w.DecodeWav(Program.PingWav);
                        if (Program.PingVista == "yams") w.ShowYams();
                        if (Program.ProvaRotore > 0) { try { System.Environment.ExitCode = await w.ProvaRotore(Program.ProvaRotore); } catch (System.Exception ex) { System.Console.Error.WriteLine(ex); System.Environment.ExitCode = 1; } }
                        if (Program.ProvaLingue != null)
                        {
                            try { System.Environment.ExitCode = await YAPING.ProvaLingue.Esegui(w, Program.ProvaLingue); } catch (System.Exception ex) { System.Console.Error.WriteLine(ex); System.Environment.ExitCode = 1; }
                            desktop.Shutdown(System.Environment.ExitCode);
                            return;
                        }
                        if (Program.PingShot != null)
                        {
                            await System.Threading.Tasks.Task.Delay(System.TimeSpan.FromSeconds(Program.PingShotSec));
                            try { if (Program.PingOpzioni != null) await w.SaveOptionsShot(Program.PingOpzioni, Program.PingShot); else await w.SaveShot(Program.PingShot); } catch (System.Exception ex) { System.Console.Error.WriteLine(ex); }
                            desktop.Shutdown();
                        }
                    };
                }
                else
                {
                    // schermata di avvio per 5 secondi, poi la finestra principale (aperta prima di chiudere l'avvio,
                    // cosi' il programma non si chiude per mancanza di finestre)
                    Istanza.AscoltaRichiami(desktop);
                    SplashWindow sp = new SplashWindow();
                    desktop.MainWindow = sp;
                    sp.Done += () =>
                    {
                        // YA-PING: all'avvio la Vista MSHV; la grafica di YA-MS con la pillola «YA-MS» nella stessa finestra
                        YAPING.MshvWindow w = new YAPING.MshvWindow();
                        desktop.MainWindow = w;
                        w.Show();
                        sp.Close();
                    };
                }
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
