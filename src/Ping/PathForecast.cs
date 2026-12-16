// YA-PING - previsione della tratta con i calcoli di YA-MS (IC8TEM, concessi in GPLv3): HOT ai due lati, lato consigliato,
// sciami attivi e fascia delle 24 ore. Si calcola in un thread a bassa priorita', mai durante una decodifica.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using YAMS;

namespace YAPING
{
    public sealed class ShowerNow
    {
        public string Name, Code;
        public double Zhr, Az, El, Eff;     // radiante visto da me; efficienza della tratta (%)
    }

    public sealed class PathForecast
    {
        public bool Valid;
        public string Message = "";
        public double DistKm, BearingDirect, BearingDxToMe;
        public double HotABearing, HotBBearing;          // da me verso gli HOT A (sinistra) e B (destra)
        public double HotADxBearing, HotBDxBearing;      // dal DX verso gli stessi punti
        public string HotAName, HotBName;                // lato geografico (ovest, est, ...)
        public double ShareA = 0.5;                      // quota del lato A adesso (0..1)
        public bool RecommendA = true;
        public List<ShowerNow> Showers = new List<ShowerNow>();
        public DateTime From;                            // ora della prima barra
        public double[] HourA = new double[24], HourB = new double[24];   // somma ZHR x efficienza / 100 per lato
        public DateTime Computed;

        static readonly string[] Winds = { "nord", "nord-est", "est", "sud-est", "sud", "sud-ovest", "ovest", "nord-ovest" };
        public static string WindName(double bearing) => Winds[(int)Math.Floor(Astro.Norm360(bearing + 22.5) / 45.0) % 8];

        static readonly object catLock = new object();
        static bool catLoaded;

        public static PathForecast Compute(LatLon home, LatLon dx, DateTime nowUtc, string dataDir)
        {
            var f = new PathForecast { Computed = nowUtc };
            lock (catLock)
            {
                if (!catLoaded) { try { Catalog.Load(dataDir); } catch { } catLoaded = true; }
            }
            PathModel m;
            lock (catLock) m = PathModel.Build(home, 0, dx, 0, MsGeometry.RadarHeightKm > 0 ? MsGeometry.RadarHeightKm : 90, 0);
            if (!m.Valid) { f.Message = m.Message; return f; }
            f.Valid = true;
            f.DistKm = m.DistKm; f.BearingDirect = m.BearingHomeToDx; f.BearingDxToMe = m.BearingDxToHome;
            f.HotABearing = m.HotA.BearingFromHome; f.HotBBearing = m.HotB.BearingFromHome;
            f.HotADxBearing = m.HotA.BearingFromDx; f.HotBDxBearing = m.HotB.BearingFromDx;
            f.HotAName = WindName(Astro.Bearing(m.Mid, m.HotA.Pos));
            f.HotBName = WindName(Astro.Bearing(m.Mid, m.HotB.Pos));

            // sciami attivi adesso
            double sa = 0, st = 0;
            foreach (var x in Active(nowUtc))
            {
                double lf; double e = m.Efficiency(x.dir, out lf);
                double az, el; Astro.AltAz(home, x.dir, out az, out el);
                f.Showers.Add(new ShowerNow { Name = x.sh.Name, Code = x.sh.Code, Zhr = x.zhr, Az = az, El = el, Eff = e });
                double w = x.zhr * e / 100.0; sa += w * lf; st += w;
            }
            f.Showers.Sort((a, b) => (b.Zhr * b.Eff).CompareTo(a.Zhr * a.Eff));
            if (st > 0) f.ShareA = sa / st;
            f.RecommendA = f.ShareA >= 0.5;

            // 24 ore: dieci ore indietro e quattordici avanti
            f.From = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, 0, 0, DateTimeKind.Utc).AddHours(-10);
            for (int h = 0; h < 24; h++)
            {
                DateTime u = f.From.AddHours(h + 0.5);
                double a = 0, b = 0;
                foreach (var x in Active(u))
                {
                    double lf; double e = m.Efficiency(x.dir, out lf);
                    double w = x.zhr * e / 100.0; a += w * lf; b += w * (1 - lf);
                }
                f.HourA[h] = a; f.HourB[h] = b;
            }
            return f;
        }

        static IEnumerable<(Shower sh, double zhr, Vec3 dir)> Active(DateTime u)
        {
            double jd = Astro.JulianDay(u), lam = Astro.SolarLongitude(jd);
            foreach (Shower sh in Catalog.Showers)
            {
                if (!sh.IsActive(u)) continue;
                double z = sh.ZhrAt(lam, u);
                if (z < 0.5) continue;
                sh.RadiantAt(lam, u, out double ra, out double dec);
                yield return (sh, z, Astro.RaDecToEcef(ra, dec, jd));
            }
        }
    }
}
