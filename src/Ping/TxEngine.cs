// YA-PING - trasmissione di un periodo: PTT acceso, attesa breve, audio del messaggio fino alla fine del periodo, PTT spento.
// Tutto in un thread suo; Stop() ferma audio e PTT subito. In ogni errore il PTT torna spento.
// Non parte mai da sola: la chiama la finestra solo con «Abilita TX» acceso dall'operatore, o con «Accorda».
// Licenza GNU GPL v3 o successiva.
using System;
using System.Threading;
using YAMS;
using YAPING.Audio;

namespace YAPING
{
    public sealed class TxEngine : IDisposable
    {
        public Rig Rig;
        public string Device = "predefinito";
        public double Level = 0.5;          // 0..1 (Vol TX)
        public int PttDelayMs = 50;         // dal PTT all'audio
        public int TailMs = 60;             // dall'ultimo campione al PTT spento
        public bool Busy => busy;
        public event Action<string> Status; // dal thread della trasmissione
        public string WavOut;               // solo per le prove: il suono va in questo file (12000 Hz) e non alla scheda audio

        readonly AudioOutput outp = AudioOutput.Create();
        volatile bool busy, stop;
        Thread th;

        /// <summary>Trasmette i campioni a 48000 Hz (±1). Ritorna subito; false se c'e' gia' una trasmissione in corso.</summary>
        public bool Send(float[] wave, string what)
        {
            if (busy || wave == null || wave.Length == 0 || Rig == null) return false;
            busy = true; stop = false;
            th = new Thread(() =>
            {
                try
                {
                    if (WavOut != null)
                    {
                        var s = new short[wave.Length / 4];
                        for (int i = 0; i < s.Length; i++) s[i] = (short)Math.Round(Math.Max(-1, Math.Min(1, wave[i * 4] * Level)) * 32000);
                        YAPING.Dsp.Wav.Write(WavOut, s, 12000);
                        Status?.Invoke("Prova: scritto " + WavOut + " (" + what + ")");
                        return;
                    }
                    if (!Rig.SetPtt(true)) { Status?.Invoke(Lang.F("PTT non acceso: {0}", Rig.Error ?? Lang.T("errore"))); return; }
                    Thread.Sleep(PttDelayMs);
                    if (stop) return;
                    if (!outp.Play(wave, Level, Device)) { Status?.Invoke(Lang.F("Audio in trasmissione: {0}", outp.Error ?? Lang.T("errore"))); return; }
                    while (outp.Playing && !stop) Thread.Sleep(10);
                    if (!stop) Thread.Sleep(TailMs);
                    Status?.Invoke(stop ? Lang.T("Trasmissione fermata") : Lang.F("Trasmesso: {0}", what));
                }
                catch (Exception ex) { Status?.Invoke(Lang.F("Trasmissione: {0}", ex.Message)); }
                finally
                {
                    try { outp.Stop(); } catch { }
                    try { Rig.SetPtt(false); } catch { }
                    busy = false;
                }
            }) { IsBackground = true, Name = "trasmissione", Priority = ThreadPriority.Highest };
            th.Start();
            return true;
        }

        /// <summary>Ferma subito audio e PTT.</summary>
        public void Stop()
        {
            stop = true;
            try { outp.Stop(); } catch { }
            th?.Join(2000); th = null;
            try { Rig?.SetPtt(false); } catch { }
        }

        public void Dispose() { Stop(); outp.Dispose(); }
    }
}
