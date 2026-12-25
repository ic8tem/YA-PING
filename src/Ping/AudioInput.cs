// YA-PING - audio in ingresso senza librerie esterne: Windows waveIn (winmm, anche Windows 7), Linux PulseAudio/PipeWire
// (libpulse-simple) o ALSA (libasound), Mac AudioQueue. Si cattura a 48000 Hz mono 16 bit e si porta a 12000 Hz con un filtro FIR.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using YAMS;

namespace YAPING.Audio
{
    public abstract class AudioInput : IDisposable
    {
        public const int CaptureRate = 48000, OutRate = 12000;
        /// <summary>Blocco di campioni a 12000 Hz (chiamato dal thread di cattura).</summary>
        public event Action<short[]> Samples;
        public string Error { get; protected set; }
        readonly Decimator4 dec = new Decimator4();

        protected void Push(short[] x48, int n)
        {
            short[] y = dec.Process(x48, n);
            if (y.Length > 0) Samples?.Invoke(y);
        }

        public abstract bool Start(string device);
        public abstract void Stop();
        public void Dispose() => Stop();

        public static AudioInput Create()
        {
            if (OperatingSystem.IsWindows()) return new WinMmInput();
            if (OperatingSystem.IsMacOS()) return new MacInput();
            return new LinuxInput();
        }

        /// <summary>Elenco dei dispositivi di ingresso (il primo e' quello di sistema).</summary>
        public static List<string> Devices()
        {
            try
            {
                if (OperatingSystem.IsWindows()) return WinMmInput.List();
                if (OperatingSystem.IsMacOS()) return new List<string> { "predefinito" };
                return LinuxInput.List();
            }
            catch { return new List<string> { "predefinito" }; }
        }
    }

    /// <summary>48000 -> 12000 Hz: FIR passa-basso (sinc con finestra di Blackman, taglio 5 kHz, 95 coefficienti).</summary>
    public sealed class Decimator4
    {
        const int Taps = 95;
        static readonly double[] h = MakeTaps();
        readonly double[] hist = new double[Taps];
        int pos, phase;

        static double[] MakeTaps()
        {
            var t = new double[Taps]; double fc = 5000.0 / 48000.0, s = 0; int m = Taps - 1;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - m / 2.0;
                double sinc = Math.Abs(x) < 1e-9 ? 2 * fc : Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x);
                double w = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / m) + 0.08 * Math.Cos(4 * Math.PI * i / m);
                t[i] = sinc * w; s += t[i];
            }
            for (int i = 0; i < Taps; i++) t[i] /= s;
            return t;
        }

        public short[] Process(short[] x, int n)
        {
            var o = new List<short>(n / 4 + 1);
            for (int i = 0; i < n; i++)
            {
                hist[pos] = x[i];
                pos = (pos + 1) % Taps;
                if (++phase == 4)
                {
                    phase = 0;
                    double acc = 0; int p = pos;
                    for (int k = 0; k < Taps; k++) { acc += h[k] * hist[p]; p = p + 1 == Taps ? 0 : p + 1; }
                    o.Add((short)Math.Max(-32767, Math.Min(32767, Math.Round(acc))));
                }
            }
            return o.ToArray();
        }
    }

    // ---------------- Windows: waveIn (winmm), presente da Windows 95 a Windows 11 ----------------
    sealed class WinMmInput : AudioInput
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEINCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwFormats; public ushort wChannels, wReserved1; }

        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(IntPtr id, ref WAVEINCAPS c, uint size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, IntPtr id, ref WAVEFORMATEX f, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        const uint WHDR_DONE = 1; const int NBuf = 8, BufSamples = 4800;   // 8 buffer da 100 ms
        IntPtr h; IntPtr[] hdrs; Thread th; volatile bool run;

        public static List<string> List()
        {
            var l = new List<string> { "predefinito" };
            uint n = waveInGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                var c = new WAVEINCAPS();
                if (waveInGetDevCapsW((IntPtr)i, ref c, (uint)Marshal.SizeOf<WAVEINCAPS>()) == 0) l.Add(c.szPname);
            }
            return l;
        }

        public override bool Start(string device)
        {
            Stop();
            IntPtr id = (IntPtr)(-1);   // WAVE_MAPPER
            var names = List();
            int k = names.IndexOf(device ?? "");
            if (k > 0) id = (IntPtr)(k - 1);
            var f = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = CaptureRate, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = CaptureRate * 2 };
            int r = waveInOpen(out h, id, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0) { Error = "waveInOpen: " + Lang.F("errore {0}", r); h = IntPtr.Zero; return false; }
            int hs = Marshal.SizeOf<WAVEHDR>();
            hdrs = new IntPtr[NBuf];
            for (int i = 0; i < NBuf; i++)
            {
                var w = new WAVEHDR { lpData = Marshal.AllocHGlobal(BufSamples * 2), dwBufferLength = BufSamples * 2 };
                hdrs[i] = Marshal.AllocHGlobal(hs);
                Marshal.StructureToPtr(w, hdrs[i], false);
                waveInPrepareHeader(h, hdrs[i], (uint)hs);
                waveInAddBuffer(h, hdrs[i], (uint)hs);
            }
            waveInStart(h);
            run = true;
            th = new Thread(Loop) { IsBackground = true, Name = "audio-in", Priority = ThreadPriority.AboveNormal };
            th.Start();
            return true;
        }

        void Loop()
        {
            int hs = Marshal.SizeOf<WAVEHDR>(); int i = 0;
            var buf = new short[BufSamples];
            int flagsOff = (int)Marshal.OffsetOf<WAVEHDR>("dwFlags"), recOff = (int)Marshal.OffsetOf<WAVEHDR>("dwBytesRecorded");
            while (run)
            {
                IntPtr p = hdrs[i];
                if ((Marshal.ReadInt32(p, flagsOff) & WHDR_DONE) == 0) { Thread.Sleep(10); continue; }
                int bytes = Marshal.ReadInt32(p, recOff);
                IntPtr data = Marshal.ReadIntPtr(p, 0);
                int n = bytes / 2;
                Marshal.Copy(data, buf, 0, n);
                try { Push(buf, n); } catch { }
                waveInUnprepareHeader(h, p, (uint)hs);
                Marshal.WriteInt32(p, flagsOff, 0);
                waveInPrepareHeader(h, p, (uint)hs);
                if (run) waveInAddBuffer(h, p, (uint)hs);
                i = (i + 1) % NBuf;
            }
        }

        public override void Stop()
        {
            run = false;
            th?.Join(500); th = null;
            if (h != IntPtr.Zero)
            {
                waveInReset(h);
                int hs = Marshal.SizeOf<WAVEHDR>();
                foreach (var p in hdrs) { waveInUnprepareHeader(h, p, (uint)hs); Marshal.FreeHGlobal(Marshal.ReadIntPtr(p, 0)); Marshal.FreeHGlobal(p); }
                waveInClose(h); h = IntPtr.Zero;
            }
        }
    }

    // ---------------- Linux: PulseAudio / PipeWire (pa_simple), altrimenti ALSA ----------------
    sealed class LinuxInput : AudioInput
    {
        [StructLayout(LayoutKind.Sequential)] struct pa_sample_spec { public int format; public uint rate; public byte channels; }
        [DllImport("libpulse-simple.so.0")] static extern IntPtr pa_simple_new(string server, string name, int dir, string dev, string stream, ref pa_sample_spec ss, IntPtr map, IntPtr attr, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_read(IntPtr s, short[] data, UIntPtr bytes, out int error);
        [DllImport("libpulse-simple.so.0")] static extern void pa_simple_free(IntPtr s);

        [DllImport("libasound.so.2")] static extern int snd_pcm_open(out IntPtr pcm, string name, int stream, int mode);
        [DllImport("libasound.so.2")] static extern int snd_pcm_set_params(IntPtr pcm, int format, int access, uint channels, uint rate, int soft, uint latency);
        [DllImport("libasound.so.2")] static extern IntPtr snd_pcm_readi(IntPtr pcm, short[] buf, UIntPtr frames);
        [DllImport("libasound.so.2")] static extern int snd_pcm_recover(IntPtr pcm, int err, int silent);
        [DllImport("libasound.so.2")] static extern int snd_pcm_close(IntPtr pcm);

        IntPtr pa, alsa; Thread th; volatile bool run;
        const int Block = 2400;   // 50 ms

        public static List<string> List()
        {
            var l = new List<string> { "predefinito" };
            // sorgenti di PulseAudio/PipeWire (pactl), poi le schede ALSA
            try
            {
                var psi = new ProcessStartInfo("pactl", "list short sources") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using var p = Process.Start(psi);
                string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(2000);
                foreach (string line in o.Split('\n'))
                {
                    string[] c = line.Split('\t');
                    if (c.Length > 1 && !c[1].EndsWith(".monitor")) l.Add("pulse:" + c[1]);
                }
            }
            catch { }
            try
            {
                foreach (string line in File.ReadAllLines("/proc/asound/cards"))
                {
                    int a = line.IndexOf('['), b = line.IndexOf(']');
                    if (a > 0 && b > a) l.Add("alsa:plughw:CARD=" + line.Substring(a + 1, b - a - 1).Trim());
                }
            }
            catch { }
            return l;
        }

        public override bool Start(string device)
        {
            Stop();
            device ??= "predefinito";
            if (!device.StartsWith("alsa:"))
            {
                try
                {
                    var ss = new pa_sample_spec { format = 3 /* S16LE */, rate = CaptureRate, channels = 1 };
                    string dev = device.StartsWith("pulse:") ? device.Substring(6) : null;
                    pa = pa_simple_new(null, "YA-PING", 2 /* RECORD */, dev, "ricezione", ref ss, IntPtr.Zero, IntPtr.Zero, out int err);
                    if (pa == IntPtr.Zero) Error = "PulseAudio: " + Lang.F("errore {0}", err);
                }
                catch (Exception ex) { Error = Lang.F("PulseAudio non disponibile: {0}", ex.Message); pa = IntPtr.Zero; }
            }
            if (pa == IntPtr.Zero)
            {
                try
                {
                    string name = device.StartsWith("alsa:") ? device.Substring(5) : "default";
                    int r = snd_pcm_open(out alsa, name, 1 /* CAPTURE */, 0);
                    if (r < 0) { Error = Lang.F("ALSA: impossibile aprire {0} ({1})", name, r); alsa = IntPtr.Zero; return false; }
                    r = snd_pcm_set_params(alsa, 2 /* S16_LE */, 3 /* RW_INTERLEAVED */, 1, CaptureRate, 1, 500000);
                    if (r < 0) { Error = Lang.F("ALSA: formato non accettato ({0})", r); snd_pcm_close(alsa); alsa = IntPtr.Zero; return false; }
                    Error = null;
                }
                catch (Exception ex) { Error = Lang.F("Nessun audio (PulseAudio e ALSA mancanti): {0}", ex.Message); return false; }
            }
            run = true;
            th = new Thread(Loop) { IsBackground = true, Name = "audio-in", Priority = ThreadPriority.AboveNormal };
            th.Start();
            return true;
        }

        void Loop()
        {
            var buf = new short[Block];
            while (run)
            {
                if (pa != IntPtr.Zero)
                {
                    if (pa_simple_read(pa, buf, (UIntPtr)(Block * 2), out int err) < 0) { Error = Lang.F("PulseAudio: lettura {0}", err); Thread.Sleep(200); continue; }
                    Push(buf, Block);
                }
                else
                {
                    long n = (long)snd_pcm_readi(alsa, buf, (UIntPtr)Block);
                    if (n < 0) { snd_pcm_recover(alsa, (int)n, 1); continue; }
                    Push(buf, (int)n);
                }
            }
        }

        public override void Stop()
        {
            run = false;
            th?.Join(1000); th = null;
            if (pa != IntPtr.Zero) { pa_simple_free(pa); pa = IntPtr.Zero; }
            if (alsa != IntPtr.Zero) { snd_pcm_close(alsa); alsa = IntPtr.Zero; }
        }
    }

    // ---------------- Mac: AudioQueue (dispositivo di ingresso di sistema) ----------------
    sealed class MacInput : AudioInput
    {
        const string AT = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
        [StructLayout(LayoutKind.Sequential)]
        struct AudioStreamBasicDescription { public double mSampleRate; public uint mFormatID, mFormatFlags, mBytesPerPacket, mFramesPerPacket, mBytesPerFrame, mChannelsPerFrame, mBitsPerChannel, mReserved; }
        delegate void InputCallback(IntPtr user, IntPtr queue, IntPtr buffer, IntPtr startTime, uint nDesc, IntPtr desc);
        [DllImport(AT)] static extern int AudioQueueNewInput(ref AudioStreamBasicDescription f, InputCallback cb, IntPtr user, IntPtr runLoop, IntPtr mode, uint flags, out IntPtr queue);
        [DllImport(AT)] static extern int AudioQueueAllocateBuffer(IntPtr q, uint bytes, out IntPtr buf);
        [DllImport(AT)] static extern int AudioQueueEnqueueBuffer(IntPtr q, IntPtr buf, uint n, IntPtr desc);
        [DllImport(AT)] static extern int AudioQueueStart(IntPtr q, IntPtr t);
        [DllImport(AT)] static extern int AudioQueueStop(IntPtr q, bool immediate);
        [DllImport(AT)] static extern int AudioQueueDispose(IntPtr q, bool immediate);

        IntPtr q; InputCallback cb; volatile bool run; short[] tmp = new short[9600];

        public override bool Start(string device)
        {
            Stop();
            var f = new AudioStreamBasicDescription
            {
                mSampleRate = CaptureRate, mFormatID = 0x6C70636D /* 'lpcm' */, mFormatFlags = 0x4 | 0x8 /* signed, packed */,
                mBytesPerPacket = 2, mFramesPerPacket = 1, mBytesPerFrame = 2, mChannelsPerFrame = 1, mBitsPerChannel = 16
            };
            cb = OnBuffer;
            int r = AudioQueueNewInput(ref f, cb, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out q);
            if (r != 0) { Error = "AudioQueue: " + Lang.F("errore {0}", r); q = IntPtr.Zero; return false; }
            for (int i = 0; i < 6; i++)
            {
                AudioQueueAllocateBuffer(q, 9600, out IntPtr b);
                AudioQueueEnqueueBuffer(q, b, 0, IntPtr.Zero);
            }
            run = true;
            r = AudioQueueStart(q, IntPtr.Zero);
            if (r != 0) { Error = Lang.F("AudioQueue: avvio {0} (permesso del microfono?)", r); return false; }
            return true;
        }

        void OnBuffer(IntPtr user, IntPtr queue, IntPtr buffer, IntPtr startTime, uint nDesc, IntPtr desc)
        {
            try
            {
                // AudioQueueBuffer: mAudioDataBytesCapacity (uint), mAudioData (puntatore, a 8 byte), mAudioDataByteSize (uint)
                IntPtr data = Marshal.ReadIntPtr(buffer, 8);
                int bytes = Marshal.ReadInt32(buffer, 16);
                int n = Math.Min(bytes / 2, tmp.Length);
                Marshal.Copy(data, tmp, 0, n);
                Push(tmp, n);
            }
            catch { }
            if (run) AudioQueueEnqueueBuffer(queue, buffer, 0, IntPtr.Zero);
        }

        public override void Stop()
        {
            run = false;
            if (q != IntPtr.Zero) { AudioQueueStop(q, true); AudioQueueDispose(q, true); q = IntPtr.Zero; }
        }
    }
}
