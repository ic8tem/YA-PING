// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - fotografie delle linguette per il controllo automatico su GitHub (opzione nascosta --screenshot)
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;

namespace YAMS
{
    public partial class MainWindow
    {
        // --screenshot <cartella> [--dx LOCATOR] [--ore H] [--carattere N]: imposta la tratta, sposta la volta celeste
        // di H ore (passi di 15 minuti), porta il carattere a N % (100-300), fotografa ogni linguetta e chiude il programma.
        public async Task RunScreenshots(string dir, string dx, double hours)
        {
            try
            {
                Directory.CreateDirectory(dir);
                // schermata di avvio: fotografata a meta' della barra
                try
                {
                    SplashWindow sp = new SplashWindow();
                    sp.Show();
                    await Task.Delay(2600);
                    PixelSize sps = new PixelSize((int)sp.Width, (int)sp.Height);
                    using (RenderTargetBitmap rtb = new RenderTargetBitmap(sps, new Vector(96, 96)))
                    {
                        rtb.Render(sp);
                        rtb.Save(Path.Combine(dir, "avvio.png"));
                    }
                    sp.Close();
                }
                catch (Exception ex) { try { File.WriteAllText(Path.Combine(dir, "errore_avvio_schermata.txt"), ex.ToString()); } catch { } }
                AddDemoTraffic();
                await Task.Delay(4000);
                if (Program.ScreenshotFontPct > 0)
                {
                    double pct = Math.Max(85, Math.Min(140, Math.Round(Program.ScreenshotFontPct / 5) * 5));
                    sldFont.Value = pct;
                    UiScale.Set(pct / 100.0);   // anche se il cursore non cambia valore
                    ApplyFontScale();
                    if (pct >= 200) SetRowsVisible(false, false);   // con caratteri grandi: comandi ripiegati
                }
                if (!string.IsNullOrEmpty(dx)) { txtDx.Text = dx; Recalc(); }
                trackTime.Value = Math.Max(trackTime.Minimum, Math.Min(trackTime.Maximum, Math.Round(hours * 4)));
                UpdateSky();
                // attende la mappa (Natural Earth) e i dati dei radar, al massimo 60 s
                for (int k = 0; k < 60 && (sky.MapLines == null || sky.MapLines.Count == 0); k++) await Task.Delay(1000);
                for (int k = 0; k < 60 && liveFetching; k++) await Task.Delay(1000);   // GMN e CMOR
                await Task.Delay(3000);
                for (int i = 0; i < tabs.Count; i++)   // tutte le linguette e sottolinguette, qualunque sia il loro numero
                {
                    tabs.Select(i);
                    PillTabs sub = tabs.Subs[i];
                    int nsub = sub == null ? 1 : sub.Count;
                    for (int k = 0; k < nsub; k++)
                    {
                        if (sub != null) sub.Select(k);
                        // traffico in diretta: ridisegno subito (di solito ogni 2 s)
                        RefreshTraffic(true);
                        await Task.Delay(1500);
                        PixelSize ps = new PixelSize(Math.Max(100, (int)Bounds.Width), Math.Max(100, (int)Bounds.Height));
                        using (RenderTargetBitmap rtb = new RenderTargetBitmap(ps, new Vector(96, 96)))
                        {
                            rtb.Render(this);
                            rtb.Save(Path.Combine(dir, "linguetta_" + (i + 1) + (sub == null ? "" : "_" + (k + 1)) + ".png"));
                        }
                    }
                    if (sub != null) sub.Select(0);
                }
                // prova: Geometria e attenuazione dopo aver cambiato la durata dei ping e il raggio iniziale
                for (int i = 0; i < tabs.Count; i++)
                {
                    PillTabs sub = tabs.Subs[i];
                    if (sub == null) continue;
                    for (int k = 0; k < sub.Count; k++)
                    {
                        sub.Select(k); tabs.Select(i);
                        await Task.Delay(300);
                        if (cmbDur == null || !cmbDur.IsEffectivelyVisible) continue;
                        int d0 = cmbDur.SelectedIndex, r0 = cmbR0.SelectedIndex;
                        cmbDur.SelectedIndex = 1 - d0;
                        await Task.Delay(1500);
                        Shot(Path.Combine(dir, "prova_durata.png"));
                        cmbR0.SelectedIndex = (r0 + 1) % 3;
                        await Task.Delay(1500);
                        Shot(Path.Combine(dir, "prova_raggio.png"));
                        cmbDur.SelectedIndex = d0; cmbR0.SelectedIndex = r0;
                        i = tabs.Count; break;
                    }
                }
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(dir, "errore.txt"), ex.ToString()); } catch { }
            }
            Close();
        }

        // per --prova-lingue (src/Ping/ProvaLingue.cs): ogni linguetta e sottolinguetta, poi il cambio di lingua
        public async Task OgniLinguetta(Func<string, Task> fai)
        {
            AddDemoTraffic();
            for (int i = 0; i < tabs.Count; i++)
            {
                tabs.Select(i);
                PillTabs sub = tabs.Subs[i];
                for (int k = 0; k < (sub == null ? 1 : sub.Count); k++)
                {
                    if (sub != null) sub.Select(k);
                    RefreshTraffic(true);
                    await Task.Delay(500);
                    await fai((i + 1) + (sub == null ? "" : "_" + (k + 1)));
                }
                if (sub != null) sub.Select(0);
            }
            tabs.Select(0);
        }

        public void CambiaLingua(string codice) { SwitchLanguage(codice); }

        void Shot(string file)
        {
            PixelSize ps = new PixelSize(Math.Max(100, (int)Bounds.Width), Math.Max(100, (int)Bounds.Height));
            using (RenderTargetBitmap rtb = new RenderTargetBitmap(ps, new Vector(96, 96)))
            {
                rtb.Render(this);
                rtb.Save(file);
            }
        }
    }
}
