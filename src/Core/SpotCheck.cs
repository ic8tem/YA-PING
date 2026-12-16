// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// Verifica della previsione sugli spot raccolti (proposta approvata dall'autore il 14/12/2026).
// Per ogni ora delle ultime 24: "osservato" = tratte con spot (300-2300 km) diviso le stazioni che trasmettono in
// quell'ora (toglie l'effetto dell'attivita' degli operatori); "previsto" = media, sulle tratte piu' usate del
// periodo, della somma ZHR x efficienza / 100 degli sciami attivi (stesso indice della riga Sigma della tabella 24 h),
// calcolata con le impostazioni correnti del programma (stile, quota, lobo). Si confronta la forma delle due curve.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace YAMS
{
    public class SpotCheckResult
    {
        public DateTime Start;                       // inizio della prima ora (UTC)
        public double[] Observed = new double[24];   // tratte con spot per stazione trasmittente (-1 = troppo pochi dati)
        public double[] Predicted = new double[24];  // indice medio delle tratte usate (-1 = non calcolato)
        public int[] Tx = new int[24], Pairs = new int[24];
        public int Spots, PathsUsed;
        public double Corr = double.NaN;             // correlazione di Pearson tra le due curve (ore con entrambi i valori)
        public int PeakObs = -1, PeakPred = -1;      // ora (0-23 da Start) del massimo osservato e previsto
    }

    public static class SpotCheck
    {
        public const int MinTx = 3;         // ore con meno trasmittenti attive non si contano
        public const int MaxPaths = 60;     // tratte (coppie di locator) su cui si calcola il previsto

        public static SpotCheckResult Compute(string dir, string band, DateTime endUtc)
        {
            SpotCheckResult r = new SpotCheckResult();
            DateTime end = new DateTime(endUtc.Year, endUtc.Month, endUtc.Day, endUtc.Hour, 0, 0, DateTimeKind.Utc).AddHours(1);
            r.Start = end.AddHours(-24);
            HashSet<string>[] tx = new HashSet<string>[24], pairs = new HashSet<string>[24];
            for (int h = 0; h < 24; h++) { tx[h] = new HashSet<string>(); pairs[h] = new HashSet<string>(); }
            Dictionary<string, int> locPairs = new Dictionary<string, int>();
            CultureInfo ci = CultureInfo.InvariantCulture;
            for (DateTime d = r.Start.Date; d <= end.Date; d = d.AddDays(1))
            {
                string f = Path.Combine(dir ?? "", d.ToString("yyyy-MM-dd", ci) + ".csv");
                if (!File.Exists(f)) continue;
                IEnumerable<string> lines;
                try { lines = File.ReadLines(f); } catch { continue; }
                foreach (string line in lines)
                {
                    string[] p = line.Split(';');
                    if (p.Length < 8 || p[0] == "utc") continue;
                    DateTime t;
                    if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", ci, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) continue;
                    int h = (int)Math.Floor((t - r.Start).TotalHours);
                    if (h < 0 || h >= 24) continue;
                    double fr;
                    if (!double.TryParse(p[1], NumberStyles.Float, ci, out fr) || MsBands.Name(fr) != band) continue;
                    string dx = p[3].Trim().ToUpperInvariant(), sp = p[4].Trim().ToUpperInvariant();
                    if (dx.Length == 0 || sp.Length == 0) continue;
                    r.Spots++;
                    tx[h].Add(dx);
                    LatLon a, b;
                    string la = p[5].Trim().ToUpperInvariant(), lb = p[6].Trim().ToUpperInvariant();
                    if (!Astro.TryLocator(la, out a) || !Astro.TryLocator(lb, out b)) continue;
                    double km = Astro.DistanceKm(a, b);
                    if (km < MsCollector.NearKmFor(fr) || km > 2300) continue;   // sotto la soglia della raccolta (diretto o tropo), oltre il singolo salto sopra 2300
                    pairs[h].Add(dx + "|" + sp);
                    string lk = la.Substring(0, Math.Min(6, la.Length)) + " " + lb.Substring(0, Math.Min(6, lb.Length));
                    int n; locPairs.TryGetValue(lk, out n); locPairs[lk] = n + 1;
                }
            }
            for (int h = 0; h < 24; h++)
            {
                r.Tx[h] = tx[h].Count; r.Pairs[h] = pairs[h].Count;
                r.Observed[h] = tx[h].Count >= MinTx ? (double)pairs[h].Count / tx[h].Count : -1;
                r.Predicted[h] = -1;
            }

            // previsto: radianti e ZHR per ogni ora (a meta' ora), poi le tratte piu' usate con le impostazioni correnti
            List<Vec3>[] dirs = new List<Vec3>[24]; List<double>[] zhr = new List<double>[24];
            for (int h = 0; h < 24; h++)
            {
                DateTime u = r.Start.AddHours(h + 0.5);
                double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd);
                dirs[h] = new List<Vec3>(); zhr[h] = new List<double>();
                foreach (Shower sh in Catalog.Showers.ToArray())
                {
                    if (!sh.IsActive(u)) continue;
                    double z = sh.ZhrAt(lam, u), ra, dec;
                    if (z < 0.5) continue;
                    sh.RadiantAt(lam, u, out ra, out dec);
                    dirs[h].Add(Astro.RaDecToEcef(ra, dec, jd)); zhr[h].Add(z);
                }
            }
            double[] sum = new double[24];
            foreach (KeyValuePair<string, int> kv in locPairs.OrderByDescending(x => x.Value).Take(MaxPaths))
            {
                string[] l = kv.Key.Split(' ');
                LatLon a, b;
                if (!Astro.TryLocator(l[0], out a) || !Astro.TryLocator(l[1], out b)) continue;
                PathModel m = PathModel.Build(a, 0, b, 0, 90, 0);
                if (!m.Valid) continue;
                r.PathsUsed++;
                for (int h = 0; h < 24; h++)
                {
                    double s = 0, lf;
                    for (int k = 0; k < dirs[h].Count; k++) s += zhr[h][k] * m.Efficiency(dirs[h][k], out lf) / 100.0;
                    sum[h] += s;
                }
            }
            if (r.PathsUsed > 0)
                for (int h = 0; h < 24; h++) r.Predicted[h] = sum[h] / r.PathsUsed;

            // correlazione e massimi
            List<double> xo = new List<double>(), xp = new List<double>();
            double bo = -1, bp = -1;
            for (int h = 0; h < 24; h++)
            {
                if (r.Observed[h] >= 0 && r.Observed[h] > bo) { bo = r.Observed[h]; r.PeakObs = h; }
                if (r.Predicted[h] >= 0 && r.Predicted[h] > bp) { bp = r.Predicted[h]; r.PeakPred = h; }
                if (r.Observed[h] >= 0 && r.Predicted[h] >= 0) { xo.Add(r.Observed[h]); xp.Add(r.Predicted[h]); }
            }
            if (xo.Count >= 4)
            {
                double mo = xo.Average(), mp = xp.Average(), so = 0, sp2 = 0, cov = 0;
                for (int i = 0; i < xo.Count; i++) { cov += (xo[i] - mo) * (xp[i] - mp); so += (xo[i] - mo) * (xo[i] - mo); sp2 += (xp[i] - mp) * (xp[i] - mp); }
                if (so > 0 && sp2 > 0) r.Corr = cov / Math.Sqrt(so * sp2);
            }
            return r;
        }
    }
}
