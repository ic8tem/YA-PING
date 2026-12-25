// YA-PING - HOT A e HOT B del corrispondente (stessi punti della grafica di YA-MS) e invio dell'azimut al rotore.
// A = a sinistra, B = a destra di chi guarda verso il corrispondente: la mia A è la sua B.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using YAMS;

namespace YAPING
{
    /// <summary>Direzione d'antenna scelta: diretta oppure uno dei due hot spot.</summary>
    public enum Aim { None = -1, Direct = 0, HotA = 1, HotB = 2 }

    public sealed class HotSpots
    {
        public const double MinKm = 50;   // sotto, YA-MS non calcola la tratta
        public double DistKm, DirectAz, AzA, AzB;
        public bool HotValid;

        /// <summary>Stesso calcolo di PathModel.ComputeHot (punti ai lati del punto medio, distanza dalla tabella AMS o scritta a mano
        /// nella grafica di YA-MS), senza le tabelle dell'efficienza.</summary>
        public static HotSpots Compute(LatLon home, LatLon dx)
        {
            var h = new HotSpots { DistKm = Astro.DistanceKm(home, dx) };
            if (h.DistKm < 1) return null;   // stesso quadrato: nessuna direzione
            h.DirectAz = Astro.Bearing(home, dx);
            if (h.DistKm < MinKm) return h;
            LatLon mid = Astro.Destination(home, h.DirectAz, h.DistKm / 2);
            double bMid = Astro.Bearing(mid, dx), off = PathModel.HotOffsetFor(h.DistKm);
            h.AzA = Astro.Bearing(home, Astro.Destination(mid, bMid - 90, off));
            h.AzB = Astro.Bearing(home, Astro.Destination(mid, bMid + 90, off));
            h.HotValid = true;
            return h;
        }

        /// <summary>Gli stessi punti dal calcolo già fatto nella grafica di YA-MS.</summary>
        public static HotSpots From(PathModel m)
        {
            if (m == null || !m.Valid) return null;
            var h = new HotSpots { DistKm = m.DistKm, DirectAz = m.BearingHomeToDx, HotValid = m.HotA != null && m.HotB != null };
            if (h.HotValid) { h.AzA = m.HotA.BearingFromHome; h.AzB = m.HotB.BearingFromHome; }
            return h;
        }

        /// <summary>Corrispondente e quadrato grande: JN70 e JN70CN sono la stessa scelta.</summary>
        public static string Key(string call, string grid) => (call ?? "").Trim().ToUpperInvariant() + "|" + ((grid ?? "").Trim().ToUpperInvariant() + "    ").Substring(0, 4);

        public bool Has(Aim a) => a == Aim.Direct || HotValid && (a == Aim.HotA || a == Aim.HotB);
        /// <summary>Gradi interi da 0 a 359 (359,6 diventa 0).</summary>
        public int Az(Aim a) => Deg(a == Aim.HotA ? AzA : a == Aim.HotB ? AzB : DirectAz);
        public static int Deg(double az) => (((int)Math.Round(az, MidpointRounding.AwayFromZero)) % 360 + 360) % 360;
        public static string Name(Aim a) => a == Aim.HotA ? "HOT A" : a == Aim.HotB ? "HOT B" : Lang.T("Diretta");
        /// <summary>Spiegazione della direzione, per i fumetti.</summary>
        public static string Aiuto(Aim a) => a == Aim.HotA ? Lang.T("HOT A: a sinistra guardando verso il corrispondente (per lui è la B)")
            : a == Aim.HotB ? Lang.T("HOT B: a destra guardando verso il corrispondente (per lui è la A)") : Lang.T("Azimut diretto verso il corrispondente");
    }

    /// <summary>YA-ROT e PstRotator ascoltano lo stesso messaggio UDP (porta 12000 di serie). Non c'è risposta: si sa solo che è partito.</summary>
    public static class RotorLink
    {
        public const int DefaultPort = 12000;
        public static readonly string[] Names = { "Nessuno", "YA-ROT", "PstRotator" };
        public static readonly string[] Keys = { "", "yarot", "pst" };

        public static string Program(Config c) { int i = Array.IndexOf(Keys, c.Get("rotore", "")); return i > 0 ? Names[i] : ""; }
        public static string Message(int az) => "<PST><AZIMUTH>" + (((az % 360) + 360) % 360).ToString(CultureInfo.InvariantCulture) + "</AZIMUTH></PST>";

        /// <summary>Manda l'azimut; null se è partito, altrimenti il motivo.</summary>
        public static string Send(string host, int port, int az)
        {
            try
            {
                byte[] b = Encoding.ASCII.GetBytes(Message(az));
                using (var u = new UdpClient(AddressFamily.InterNetwork)) u.Send(b, b.Length, host, port);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>--prova-hot PORTA: senza finestra, gradi uguali a YA-MS e messaggio a un finto rotore su 127.0.0.1.</summary>
        public static int Prova(int porta)
        {
            int bad = 0;
            void Ok(bool c, string s) { if (!c) bad++; Console.WriteLine((c ? "ok   " : "NO   ") + s); }
            Astro.TryLocator("JN70CN", out LatLon casa);
            foreach (bool auto in new[] { true, false })
            {
                PathModel.HotSpotAuto = auto; PathModel.HotSpotOffsetKm = 150;
                foreach (string q in new[] { "JN61", "JN45", "JO43", "JO65", "KP20", "IO91WM", "KM18", "FN20" })
                {
                    Astro.TryLocator(q, out LatLon p);
                    var h = HotSpots.Compute(casa, p); var m = PathModel.Build(casa, 0, p, 0, 90, 0, false);
                    Ok(h.HotValid && h.Az(Aim.HotA) == HotSpots.Deg(m.HotA.BearingFromHome) && h.Az(Aim.HotB) == HotSpots.Deg(m.HotB.BearingFromHome) && h.Az(Aim.Direct) == HotSpots.Deg(m.BearingHomeToDx),
                       (auto ? "AMS    " : "150 km ") + q + " " + h.DistKm.ToString("F0") + " km: diretta " + h.Az(Aim.Direct) + ", A " + h.Az(Aim.HotA) + ", B " + h.Az(Aim.HotB));
                }
            }
            PathModel.HotSpotAuto = true;
            Ok(HotSpots.Compute(casa, casa) == null, "stesso quadrato: nessuna direzione");
            Ok(HotSpots.Deg(359.6) == 0 && HotSpots.Deg(-0.6) == 359, "gradi intorno a zero");
            using (var finto = new UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, porta)))
            {
                finto.Client.ReceiveTimeout = 1000;
                foreach (int az in new[] { 0, 7, 347, 360 })
                {
                    string err = Send("127.0.0.1", porta, az), r = "";
                    var da = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                    try { r = Encoding.ASCII.GetString(finto.Receive(ref da)); } catch (SocketException) { }
                    Ok(err == null && r == "<PST><AZIMUTH>" + az % 360 + "</AZIMUTH></PST>", "finto rotore: " + r);
                }
            }
            Ok(Send("nome.non.valido.invalid", porta, 10) != null, "indirizzo sbagliato: errore segnalato");
            Console.WriteLine(bad == 0 ? "prova HOT: tutto giusto" : "prova HOT: " + bad + " errori");
            return bad == 0 ? 0 : 1;
        }
    }
}
