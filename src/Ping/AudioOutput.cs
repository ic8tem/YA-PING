// YA-PING - audio in uscita verso la radio, senza librerie esterne: Windows waveOut (winmm, anche Windows 7),
// Linux PulseAudio/PipeWire (libpulse-simple) o ALSA (libasound), Mac AudioQueue. 48000 Hz mono 16 bit.
// Play() non blocca: il suono va in un thread e Stop() lo interrompe subito (Ferma TX).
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
    public abstract class AudioOutput : IDisposable
    {
        public const int Rate = 48000;
        public string Error { get; protected set; }
        public bool Playing => playing;
        /// <summary>Fine del suono (finito o fermato), dal thread dell'audio.</summary>
        public event Action Finished;

        protected volatile bool playing, abort;
        Thread th;

        /// <summary>Suona i campioni (±1) con il livello dato (0..1). Ritorna false se il dispositivo non si apre.</summary>
        public bool Play(float[] x, double level, string device)
        {
            Stop();
            if (x == null || x.Length == 0) return false;
            level = Math.Max(0, Math.Min(1, level));
            var s = new short[x.Length];
            for (int i = 0; i < x.Length; i++) s[i] = (short)Math.Round(Math.Max(-1, Math.Min(1, x[i] * level)) * 32000);
            Error = null;
            if (!Open(device)) return false;
            abort = false; playing = true;
            th = new Thread(() =>
            {
                try { Write(s); } catch (Exception ex) { Error = ex.Message; }
                finally { try { Close(); } catch { } playing = false; Finished?.Invoke(); }
            }) { IsBackground = true, Name = "audio-out", Priority = ThreadPriority.Highest };
            th.Start();
            return true;
        }

        public void Stop()
        {
            abort = true;
            Interrupt();
            th?.Join(1500); th = null;
        }

        public void Dispose() => Stop();
        protected abstract bool Open(string device);
        protected abstract void Write(short[] s);   // ritorna a suono finito o con abort
        protected virtual void Interrupt() { }
        protected abstract void Close();

        public static AudioOutput Create()
        {
            if (OperatingSystem.IsWindows()) return new WinMmOutput();
            if (OperatingSystem.IsMacOS()) return new MacOutput();
            return new LinuxOutput();
        }

        /// <summary>Elenco dei dispositivi di uscita (il primo e' quello di sistema).</summary>
        public static List<string> Devices()
        {
            try
            {
                if (OperatingSystem.IsWindows()) return WinMmOutput.List();
                if (OperatingSystem.IsMacOS()) return new List<string> { "predefinito" };
                return LinuxOutput.List();
            }
            catch { return new List<string> { "predefinito" }; }
        }
    }

    // ---------------- Windows: waveOut ----------------
    sealed class WinMmOutput : AudioOutput
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEOUTCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwFormats; public ushort wChannels, wReserved1; public uint dwSupport; }

        [DllImport("winmm.dll")] static extern uint waveOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveOutGetDevCapsW(IntPtr id, ref WAVEOUTCAPS c, uint size);
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, IntPtr id, ref WAVEFORMATEX f, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        const uint WHDR_DONE = 1; const int NBuf = 4, BufSamples = 4800;   // 4 buffer da 100 ms in coda
        IntPtr h;

        public static List<string> List()
        {
            var l = new List<string> { "predefinito" };
            uint n = waveOutGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                var c = new WAVEOUTCAPS();
                if (waveOutGetDevCapsW((IntPtr)i, ref c, (uint)Marshal.SizeOf<WAVEOUTCAPS>()) == 0) l.Add(c.szPname);
            }
            return l;
        }

        protected override bool Open(string device)
        {
            IntPtr id = (IntPtr)(-1);
            var names = List();
            int k = names.IndexOf(device ?? "");
            if (k > 0) id = (IntPtr)(k - 1);
            var f = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = Rate, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = Rate * 2 };
            int r = waveOutOpen(out h, id, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0) { Error = "waveOutOpen: " + Lang.F("errore {0}", r); h = IntPtr.Zero; return false; }
            return true;
        }

        protected override void Write(short[] s)
        {
            int hs = Marshal.SizeOf<WAVEHDR>();
            int flagsOff = (int)Marshal.OffsetOf<WAVEHDR>("dwFlags");
            var hdrs = new IntPtr[NBuf]; var used = new bool[NBuf];
            for (int i = 0; i < NBuf; i++)
            {
                var w = new WAVEHDR { lpData = Marshal.AllocHGlobal(BufSamples * 2), dwBufferLength = BufSamples * 2 };
                hdrs[i] = Marshal.AllocHGlobal(hs);
                Marshal.StructureToPtr(w, hdrs[i], false);
            }
            try
            {
                int pos = 0, b = 0;
                while (!abort && pos < s.Length)
                {
                    IntPtr p = hdrs[b];
                    if (used[b])
                    {
                        if ((Marshal.ReadInt32(p, flagsOff) & WHDR_DONE) == 0) { Thread.Sleep(5); continue; }
                        waveOutUnprepareHeader(h, p, (uint)hs); used[b] = false;
                    }
                    int n = Math.Min(BufSamples, s.Length - pos);
                    Marshal.Copy(s, pos, Marshal.ReadIntPtr(p, 0), n);
                    Marshal.WriteInt32(p, (int)Marshal.OffsetOf<WAVEHDR>("dwBufferLength"), n * 2);
                    Marshal.WriteInt32(p, flagsOff, 0);
                    waveOutPrepareHeader(h, p, (uint)hs);
                    waveOutWrite(h, p, (uint)hs);
                    used[b] = true; pos += n; b = (b + 1) % NBuf;
                }
                // aspetta la fine dei buffer in coda
                for (int i = 0; i < NBuf && !abort; i++)
                    while (used[i] && !abort && (Marshal.ReadInt32(hdrs[i], flagsOff) & WHDR_DONE) == 0) Thread.Sleep(5);
                if (abort) waveOutReset(h);
            }
            finally
            {
                waveOutReset(h);
                for (int i = 0; i < NBuf; i++) { waveOutUnprepareHeader(h, hdrs[i], (uint)hs); Marshal.FreeHGlobal(Marshal.ReadIntPtr(hdrs[i], 0)); Marshal.FreeHGlobal(hdrs[i]); }
            }
        }

        protected override void Close() { if (h != IntPtr.Zero) { waveOutClose(h); h = IntPtr.Zero; } }
    }

    // ---------------- Linux: PulseAudio / PipeWire (pa_simple), altrimenti ALSA ----------------
    sealed class LinuxOutput : AudioOutput
    {
        [StructLayout(LayoutKind.Sequential)] struct pa_sample_spec { public int format; public uint rate; public byte channels; }
        [StructLayout(LayoutKind.Sequential)] struct pa_buffer_attr { public uint maxlength, tlength, prebuf, minreq, fragsize; }
        [DllImport("libpulse-simple.so.0")] static extern IntPtr pa_simple_new(string server, string name, int dir, string dev, string stream, ref pa_sample_spec ss, IntPtr map, ref pa_buffer_attr attr, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_write(IntPtr s, short[] data, UIntPtr bytes, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_drain(IntPtr s, out int error);
        [DllImport("libpulse-simple.so.0")] static extern int pa_simple_flush(IntPtr s, out int error);
        [DllImport("libpulse-simple.so.0")] static extern void pa_simple_free(IntPtr s);

        [DllImport("libasound.so.2")] static extern int snd_pcm_open(out IntPtr pcm, string name, int stream, int mode);
        [DllImport("libasound.so.2")] static extern int snd_pcm_set_params(IntPtr pcm, int format, int access, uint channels, uint rate, int soft, uint latency);
        [DllImport("libasound.so.2")] static extern IntPtr snd_pcm_writei(IntPtr pcm, short[] buf, UIntPtr frames);
        [DllImport("libasound.so.2")] static extern int snd_pcm_recover(IntPtr pcm, int err, int silent);
        [DllImport("libasound.so.2")] static extern int snd_pcm_drain(IntPtr pcm);
        [DllImport("libasound.so.2")] static extern int snd_pcm_drop(IntPtr pcm);
        [DllImport("libasound.so.2")] static extern int snd_pcm_close(IntPtr pcm);

        IntPtr pa, alsa;
        const int Block = 2400;   // 50 ms

        public static List<string> List()
        {
            var l = new List<string> { "predefinito" };
            try
            {
                var psi = new ProcessStartInfo("pactl", "list short sinks") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using var p = Process.Start(psi);
                string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(2000);
                foreach (string line in o.Split('\n'))
                {
                    string[] c = line.Split('\t');
                    if (c.Length > 1) l.Add("pulse:" + c[1]);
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

        protected override bool Open(string device)
        {
            device ??= "predefinito";
            if (!device.StartsWith("alsa:"))
            {
                try
                {
                    var ss = new pa_sample_spec { format = 3 /* S16LE */, rate = Rate, channels = 1 };
                    // coda corta (150 ms): Ferma TX deve fermare il suono subito
                    uint t = Rate * 2 * 150 / 1000;
                    var attr = new pa_buffer_attr { maxlength = uint.MaxValue, tlength = t, prebuf = uint.MaxValue, minreq = uint.MaxValue, fragsize = uint.MaxValue };
                    string dev = device.StartsWith("pulse:") ? device.Substring(6) : null;
                    pa = pa_simple_new(null, "YA-PING", 1 /* PLAYBACK */, dev, "trasmissione", ref ss, IntPtr.Zero, ref attr, out int err);
                    if (pa == IntPtr.Zero) Error = "PulseAudio: " + Lang.F("errore {0}", err);
                }
                catch (Exception ex) { Error = Lang.F("PulseAudio non disponibile: {0}", ex.Message); pa = IntPtr.Zero; }
            }
            if (pa != IntPtr.Zero) return true;
            try
            {
                string name = device.StartsWith("alsa:") ? device.Substring(5) : "default";
                int r = snd_pcm_open(out alsa, name, 0 /* PLAYBACK */, 0);
                if (r < 0) { Error = Lang.F("ALSA: impossibile aprire {0} ({1})", name, r); alsa = IntPtr.Zero; return false; }
                r = snd_pcm_set_params(alsa, 2 /* S16_LE */, 3 /* RW_INTERLEAVED */, 1, Rate, 1, 150000);
                if (r < 0) { Error = Lang.F("ALSA: formato non accettato ({0})", r); snd_pcm_close(alsa); alsa = IntPtr.Zero; return false; }
                Error = null;
                return true;
            }
            catch (Exception ex) { Error = Lang.F("Nessun audio (PulseAudio e ALSA mancanti): {0}", ex.Message); return false; }
        }

        protected override void Write(short[] s)
        {
            var buf = new short[Block];
            int pos = 0;
            while (!abort && pos < s.Length)
            {
                int n = Math.Min(Block, s.Length - pos);
                Array.Copy(s, pos, buf, 0, n);
                if (pa != IntPtr.Zero)
                {
                    if (pa_simple_write(pa, buf, (UIntPtr)(n * 2), out int err) < 0) { Error = Lang.F("PulseAudio: scrittura {0}", err); return; }
                }
                else
                {
                    long w = (long)snd_pcm_writei(alsa, buf, (UIntPtr)n);
                    if (w < 0) { snd_pcm_recover(alsa, (int)w, 1); continue; }
                    n = (int)w;
                }
                pos += n;
            }
            if (abort) { if (pa != IntPtr.Zero) pa_simple_flush(pa, out _); else if (alsa != IntPtr.Zero) snd_pcm_drop(alsa); }
            else { if (pa != IntPtr.Zero) pa_simple_drain(pa, out _); else if (alsa != IntPtr.Zero) snd_pcm_drain(alsa); }
        }

        protected override void Close()
        {
            if (pa != IntPtr.Zero) { pa_simple_free(pa); pa = IntPtr.Zero; }
            if (alsa != IntPtr.Zero) { snd_pcm_close(alsa); alsa = IntPtr.Zero; }
        }
    }

    // ---------------- Mac: AudioQueue (uscita di sistema) ----------------
    sealed class MacOutput : AudioOutput
    {
        const string AT = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
        [StructLayout(LayoutKind.Sequential)]
        struct AudioStreamBasicDescription { public double mSampleRate; public uint mFormatID, mFormatFlags, mBytesPerPacket, mFramesPerPacket, mBytesPerFrame, mChannelsPerFrame, mBitsPerChannel, mReserved; }
        delegate void OutputCallback(IntPtr user, IntPtr queue, IntPtr buffer);
        [DllImport(AT)] static extern int AudioQueueNewOutput(ref AudioStreamBasicDescription f, OutputCallback cb, IntPtr user, IntPtr runLoop, IntPtr mode, uint flags, out IntPtr queue);
        [DllImport(AT)] static extern int AudioQueueAllocateBuffer(IntPtr q, uint bytes, out IntPtr buf);
        [DllImport(AT)] static extern int AudioQueueEnqueueBuffer(IntPtr q, IntPtr buf, uint n, IntPtr desc);
        [DllImport(AT)] static extern int AudioQueueStart(IntPtr q, IntPtr t);
        [DllImport(AT)] static extern int AudioQueueStop(IntPtr q, bool immediate);
        [DllImport(AT)] static extern int AudioQueueDispose(IntPtr q, bool immediate);

        const int BufBytes = 9600;   // 100 ms
        IntPtr q; OutputCallback cb; short[] data; int pos; readonly ManualResetEventSlim done = new ManualResetEventSlim();

        protected override bool Open(string device)
        {
            var f = new AudioStreamBasicDescription
            {
                mSampleRate = Rate, mFormatID = 0x6C70636D /* 'lpcm' */, mFormatFlags = 0x4 | 0x8,
                mBytesPerPacket = 2, mFramesPerPacket = 1, mBytesPerFrame = 2, mChannelsPerFrame = 1, mBitsPerChannel = 16
            };
            cb = OnBuffer;
            int r = AudioQueueNewOutput(ref f, cb, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out q);
            if (r != 0) { Error = "AudioQueue: " + Lang.F("errore {0}", r); q = IntPtr.Zero; return false; }
            return true;
        }

        void Fill(IntPtr buffer)
        {
            // AudioQueueBuffer: mAudioDataBytesCapacity (uint), mAudioData (puntatore, a 8 byte), mAudioDataByteSize (uint)
            IntPtr p = Marshal.ReadIntPtr(buffer, 8);
            int n = Math.Min(BufBytes / 2, data.Length - pos);
            if (n <= 0 || abort) { Marshal.WriteInt32(buffer, 16, 0); done.Set(); return; }
            Marshal.Copy(data, pos, p, n);
            Marshal.WriteInt32(buffer, 16, n * 2);
            pos += n;
            AudioQueueEnqueueBuffer(q, buffer, 0, IntPtr.Zero);
        }

        void OnBuffer(IntPtr user, IntPtr queue, IntPtr buffer) { try { Fill(buffer); } catch { done.Set(); } }

        protected override void Write(short[] s)
        {
            data = s; pos = 0; done.Reset();
            for (int i = 0; i < 3; i++) { AudioQueueAllocateBuffer(q, BufBytes, out IntPtr b); Fill(b); }
            AudioQueueStart(q, IntPtr.Zero);
            while (!done.Wait(20)) { if (abort) break; }
            if (!abort) Thread.Sleep(300);   // ultimi buffer ancora in riproduzione
        }

        protected override void Interrupt() => done.Set();

        protected override void Close()
        {
            if (q != IntPtr.Zero) { AudioQueueStop(q, true); AudioQueueDispose(q, true); q = IntPtr.Zero; }
        }
    }
}
