// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// Linguetta "Verifica sugli spot": confronto ora per ora tra gli spot raccolti e la previsione del programma
// (proposta approvata dall'autore il 14/12/2026). Calcolo in Core/SpotCheck.cs.
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace YAMS
{
    public partial class MainWindow
    {
        SimpleChart chartCheck;
        TextBlock lblCheck;
        bool checkBusy;

        void BuildSpotCheckTab()
        {
            DockPanel p = Page(Lang.T("Verifica sugli spot"));
            Button bRun = B(Lang.T("Calcola sulle ultime 24 ore"));
            lblCheck = new TextBlock { Foreground = Pal.B(Pal.Muted), Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            bRun.Click += async (s, e) => await RunSpotCheck();
            DockTop(p, Row(bRun, lblCheck));
            DockTop(p, new TextBlock
            {
                Text = Lang.T("Spot della raccolta dati nella banda scelta in alto, tratte tra 500 (≥ 144 MHz: 650) e 2300 km. Osservato: tratte con spot divise per le stazioni che trasmettono in quell'ora (toglie l'effetto dell'attività). Previsto: indice degli sciami sulle 60 tratte più usate, con le impostazioni attuali. Curve riportate al proprio massimo: conta la forma. Le meteore sporadiche non sono nel previsto."),
                TextWrapping = TextWrapping.Wrap, Foreground = Pal.B(Pal.Muted), Margin = new Thickness(8, 2, 8, 6)
            });
            chartCheck = new SimpleChart { Title = Lang.T("Osservato e previsto, ora per ora (UTC)"), YLabel = Lang.T("% del massimo") };
            p.Children.Add(chartCheck);
        }

        async Task RunSpotCheck()
        {
            if (checkBusy) return;
            checkBusy = true;
            string band = (cmbBand?.SelectedItem as string) ?? "144";
            lblCheck.Text = Lang.T("Calcolo in corso...");
            try
            {
                SpotCheckResult r = await Task.Run(() => SpotCheck.Compute(MsCollector.Dir, band, DateTime.UtcNow));
                ShowSpotCheck(r, band);
            }
            catch (Exception ex) { lblCheck.Text = ex.Message; }
            finally { checkBusy = false; }
        }

        void ShowSpotCheck(SpotCheckResult r, string band)
        {
            double mo = 0, mp = 0;
            for (int h = 0; h < 24; h++) { mo = Math.Max(mo, r.Observed[h]); mp = Math.Max(mp, r.Predicted[h]); }
            double[] o = new double[24], pr = new double[24];
            string[] x = new string[24];
            for (int h = 0; h < 24; h++)
            {
                o[h] = r.Observed[h] >= 0 && mo > 0 ? 100 * r.Observed[h] / mo : -1;
                pr[h] = r.Predicted[h] >= 0 && mp > 0 ? 100 * r.Predicted[h] / mp : -1;
                x[h] = r.Start.AddHours(h).ToString("HH");
            }
            chartCheck.Series.Clear();
            chartCheck.Series.Add(new ChartSeries { Name = Lang.T("Osservato (tratte per stazione attiva)"), Color = Pal.Ink(Pal.Azure), Values = o, LineWidth = 2.5 });
            chartCheck.Series.Add(new ChartSeries { Name = Lang.T("Previsto (indice degli sciami)"), Color = Pal.Ink(Pal.Orange), Values = pr, LineWidth = 2.5 });
            chartCheck.XLabels = x; chartCheck.XLabelEvery = 2; chartCheck.YMaxFixed = 100;
            chartCheck.InvalidateVisual();
            if (r.Spots == 0) { lblCheck.Text = Lang.F("Nessuno spot nei {0} MHz nelle ultime 24 ore: avvia la raccolta dati (PSKReporter MQTT) e riprova più tardi.", band); return; }
            string corr = double.IsNaN(r.Corr) ? "-" : r.Corr.ToString("F2");
            string po = r.PeakObs >= 0 ? r.Start.AddHours(r.PeakObs).ToString("dd/MM HH") : "-";
            string pp = r.PeakPred >= 0 ? r.Start.AddHours(r.PeakPred).ToString("dd/MM HH") : "-";
            lblCheck.Text = Lang.F("{0} MHz: {1} spot, {2} tratte calcolate. Massimo osservato {3} UTC, massimo previsto {4} UTC. Correlazione tra le curve: {5} (1 = stessa forma, 0 = nessun legame).", band, r.Spots, r.PathsUsed, po, pp, corr);
        }
    }
}
