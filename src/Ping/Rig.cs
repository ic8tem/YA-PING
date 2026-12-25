// YA-PING - comando della radio: PTT e frequenza.
//   PTT: VOX (nessun comando), RTS o DTR su una porta seriale, oppure CAT con Hamlib rigctld (rete, porta 4532).
//   Frequenza: CAT con rigctld (comandi «F» e «f»); senza CAT la frequenza si regola sulla radio.
// rigctld e' il server di Hamlib (gratuito, Windows 7, Linux, Mac): si avvia a parte con il modello della radio, per esempio
//   rigctld -m 3073 -r COM5 -s 19200     (IC-7300)
// Licenza GNU GPL v3 o successiva.
using System;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Text;
using YAMS;

namespace YAPING
{
    public enum PttMode { Vox, Rts, Dtr, Cat }

    public sealed class Rig : IDisposable
    {
        public PttMode Ptt = PttMode.Vox;
        public string SerialPortName = "";       // per RTS/DTR
        public bool UseCat;                       // frequenza dalla radio con rigctld
        public string CatHost = "127.0.0.1";
        public int CatPort = 4532;
        public string Error { get; private set; }
        public bool PttOn { get; private set; }

        SerialPort sp;
        TcpClient tcp; NetworkStream ns; StreamReader rd;
        readonly object lk = new object();

        public static Rig FromConfig(Config c)
        {
            var r = new Rig();
            Enum.TryParse(c.Get("ptt", "Vox"), true, out r.Ptt);
            r.SerialPortName = c.Get("ptt_porta", "");
            r.UseCat = c.GetB("cat", false);
            r.CatHost = c.Get("cat_host", "127.0.0.1");
            r.CatPort = (int)c.GetD("cat_porta", 4532);
            return r;
        }

        public static string[] SerialPorts() { try { return SerialPort.GetPortNames(); } catch { return new string[0]; } }

        bool NeedCat => UseCat || Ptt == PttMode.Cat;

        /// <summary>Apre porta seriale e/o CAT. Non tocca il PTT (resta spento).</summary>
        public bool Open()
        {
            Close();
            Error = null;
            try
            {
                if (Ptt == PttMode.Rts || Ptt == PttMode.Dtr)
                {
                    if (string.IsNullOrWhiteSpace(SerialPortName)) { Error = Lang.T("PTT: scegli la porta seriale in Opzioni > Radio e audio"); return false; }
                    sp = new SerialPort(SerialPortName) { RtsEnable = false, DtrEnable = false, Handshake = Handshake.None };
                    sp.Open();
                    sp.RtsEnable = false; sp.DtrEnable = false;
                }
                if (NeedCat)
                {
                    tcp = new TcpClient();
                    var ar = tcp.BeginConnect(CatHost, CatPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(2000) || !tcp.Connected) { Error = Lang.F("CAT: rigctld non risponde su {0} (è avviato?)", CatHost + ":" + CatPort); Close(); return false; }
                    tcp.EndConnect(ar);
                    tcp.NoDelay = true; tcp.ReceiveTimeout = 2000; tcp.SendTimeout = 2000;
                    ns = tcp.GetStream(); rd = new StreamReader(ns, Encoding.ASCII);
                }
                return true;
            }
            catch (Exception ex) { Error = (sp != null ? "PTT " + SerialPortName + ": " : "CAT: ") + ex.Message; Close(); return false; }
        }

        string Cmd(string c)
        {
            lock (lk)
            {
                if (ns == null) throw new InvalidOperationException(Lang.T("CAT non collegato"));
                var b = Encoding.ASCII.GetBytes(c + "\n");
                ns.Write(b, 0, b.Length);
                return rd.ReadLine() ?? "";
            }
        }

        /// <summary>PTT acceso o spento. Con VOX non fa nulla. Ritorna false se il comando non e' andato.</summary>
        public bool SetPtt(bool on)
        {
            try
            {
                switch (Ptt)
                {
                    case PttMode.Vox: break;
                    case PttMode.Rts: if (sp == null) return false; sp.RtsEnable = on; break;
                    case PttMode.Dtr: if (sp == null) return false; sp.DtrEnable = on; break;
                    case PttMode.Cat:
                        string r = Cmd("T " + (on ? "1" : "0"));
                        if (!r.StartsWith("RPRT 0")) { Error = Lang.F("CAT: PTT rifiutato ({0})", r); if (on) return false; }
                        break;
                }
                PttOn = on;
                return true;
            }
            catch (Exception ex) { Error = "PTT: " + ex.Message; if (!on) PttOn = false; return false; }
        }

        /// <summary>Frequenza in MHz alla radio (solo con CAT).</summary>
        public bool SetFreq(double mhz)
        {
            if (!NeedCat || ns == null) return false;
            try
            {
                string r = Cmd("F " + Math.Round(mhz * 1e6).ToString("0", CultureInfo.InvariantCulture));
                if (!r.StartsWith("RPRT 0")) { Error = Lang.F("CAT: frequenza rifiutata ({0})", r); return false; }
                return true;
            }
            catch (Exception ex) { Error = "CAT: " + ex.Message; return false; }
        }

        public double GetFreq()
        {
            if (ns == null) return 0;
            try { string r = Cmd("f"); return double.TryParse(r.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double hz) ? hz / 1e6 : 0; }
            catch { return 0; }
        }

        public void Close()
        {
            // prima di chiudere il PTT torna sempre spento
            try { if (PttOn) SetPtt(false); } catch { }
            try { if (sp != null) { sp.RtsEnable = false; sp.DtrEnable = false; sp.Close(); } } catch { }
            sp = null;
            try { rd?.Dispose(); ns?.Dispose(); tcp?.Close(); } catch { }
            rd = null; ns = null; tcp = null;
            PttOn = false;
        }

        public void Dispose() => Close();
    }
}
