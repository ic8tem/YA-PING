// YA-PING - Licenza GNU GPL v3 o successiva.
// prova del porting in C# di nbm_ms_txgen.cpp e genmesage_msk.cpp di MSHV (LZ2HV), copia NBMODES-IC8TEM (src/Dsp/Tx).
//  cmp  : confronto con il riferimento nativo di MSHV (programma txref, variabile TXREF)
//  rt   : andata e ritorno: onda a 12000 Hz + rumore -> WAV 16 bit -> decoder di YA-PING
//  wav MODO[:A|B] "messaggio" file.wav [rate] [periodo] : scrive l'onda pulita
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using YAPING.Dsp;
using YAPING.Dsp.Tx;

static class Prova
{
    static string TxRef = Environment.GetEnvironmentVariable("TXREF") ?? "/tmp/claude-0/s/326662963403/scratchpad/txref/b/txref";
    static string Tmp = Environment.GetEnvironmentVariable("TXTMP") ?? Path.GetTempPath();

    static readonly string[] Old =
    {
        "CQ IC8TEM JN70", "IC8TEM SM7XXX JO65", "SM7XXX IC8TEM 26", "IC8TEM SM7XXX R26", "RRR", "73", "TNX QSO 73 GL"
    };
    static readonly string[] Msk =
    {
        "CQ IC8TEM JN70", "IC8TEM SM7XXX JO65", "SM7XXX IC8TEM R+02", "IC8TEM SM7XXX -05", "SM7XXX IC8TEM RRR",
        "IC8TEM SM7XXX RR73", "SM7XXX IC8TEM 73", "TNX 73 GL"
    };
    static readonly string[] Msk40 = { "<SM7XXX IC8TEM> R+03", "<IC8TEM SM7XXX> RRR", "<SM7XXX IC8TEM> 73", "<IC8TEM SM7XXX> R+10", "<IC8TEM SM7XXX> +06" };

    sealed class Caso { public MsMode M; public char S = 'A'; public string Msg; public int RefId; public bool Sh; public string Nome; }

    static List<Caso> Casi()
    {
        var l = new List<Caso>();
        foreach (var m in Msk) l.Add(new Caso { M = MsMode.MSK144, Msg = m, RefId = 0, Nome = "MSK144" });
        foreach (var m in Msk40) l.Add(new Caso { M = MsMode.MSK144, Msg = m, RefId = 0, Nome = "MSK40" });
        // «Sh»: messaggi normali che diventano MSK40
        foreach (var m in new[] { "SM7XXX IC8TEM R+02", "SM7XXX IC8TEM R-07", "SM7XXX IC8TEM RRR", "SM7XXX IC8TEM 73" })
            l.Add(new Caso { M = MsMode.MSK144, Msg = m, RefId = 0, Sh = true, Nome = "MSK40 Sh" });
        foreach (var m in Old) l.Add(new Caso { M = MsMode.FSK441, Msg = m, RefId = 2, Nome = "FSK441" });
        foreach (var m in Old) l.Add(new Caso { M = MsMode.JTMS, Msg = m, RefId = 1, Nome = "JTMS" });
        foreach (var m in Old) l.Add(new Caso { M = MsMode.ISCAT, S = 'A', Msg = m, RefId = 4, Nome = "ISCAT-A" });
        foreach (var m in Old) l.Add(new Caso { M = MsMode.ISCAT, S = 'B', Msg = m, RefId = 5, Nome = "ISCAT-B" });
        foreach (var m in Old) l.Add(new Caso { M = MsMode.JT6M, Msg = m, RefId = 6, Nome = "JT6M" });
        return l;
    }

    static MsTxOptions Opz(Caso c, bool pulito, bool exact = true)
    {
        var o = new MsTxOptions { MskShort = c.Sh, MyCall = "IC8TEM", HisCall = "SM7XXX", ExactNative = exact };
        if (pulito) { o.StartDelaySec = 0; o.StopBeforeEndSec = 0; }
        return o;
    }

    static double[] Ref(int id, string msg)
    {
        string f = Path.Combine(Tmp, "txref_" + Process.GetCurrentProcess().Id + ".f64");
        var psi = new ProcessStartInfo(TxRef) { RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(id.ToString()); psi.ArgumentList.Add(msg); psi.ArgumentList.Add(f);
        using (var p = Process.Start(psi)) { p.StandardError.ReadToEnd(); p.WaitForExit(); }
        byte[] b = File.ReadAllBytes(f);
        File.Delete(f);
        double[] r = new double[b.Length / 8];
        Buffer.BlockCopy(b, 0, r, 0, b.Length);
        return r;
    }

    static double MaxDiff(float[] y, Func<int, double> r, int from, int to) => MaxDiff(y, r, from, to, out _, out _);
    static double MaxDiff(float[] y, Func<int, double> r, int from, int to, out int at, out double rms)
    {
        double m = 0, s2 = 0;
        at = from;
        for (int i = from; i < to; i++)
        {
            double d = Math.Abs(y[i] - r(i));
            s2 += d * d;
            if (d > m) { m = d; at = i; }
        }
        rms = Math.Sqrt(s2 / Math.Max(1, to - from));
        return m;
    }

    static int Cmp()
    {
        Console.WriteLine("modo\tmessaggio\tonda(campioni@nativa)\tlung.\t|d| esatto\t|d| fase calcolata\t|d| 48k o 12k\ttesto inviato");
        double peggio = 0;
        foreach (var c in Casi())
        {
            var o = Opz(c, true);
            float[] y;
            string err;
            MsTxInfo inf;
            if (c.M == MsMode.MSK144)
            {
                y = MsTxGen.Generate(c.M, c.S, c.Msg, 48000, 1500, 15, o, out err, out inf);
                if (y == null) { Console.WriteLine(c.Nome + "\t" + c.Msg + "\tERRORE " + err); peggio = 1; continue; }
                double[] r = Ref(0, inf.GeneratorText);
                bool lenOk = r.Length == inf.WaveSamples && y.Length == 15 * 48000;
                double d1 = MaxDiff(y, i => r[i % r.Length], 0, y.Length);
                float[] ya = MsTxGen.Generate(c.M, c.S, c.Msg, 48000, 1500, 15, Opz(c, true, false), out err);
                double d2 = MaxDiff(ya, i => r[i % r.Length], 0, ya.Length);
                float[] y12 = MsTxGen.Generate(c.M, c.S, c.Msg, 12000, 1500, 15, o, out err);
                double d3 = MaxDiff(y12, i => r[(4 * i) % r.Length], 0, y12.Length);   // 12000 = un campione ogni 4 dei 48000
                peggio = Math.Max(peggio, Math.Max(d1, Math.Max(d2, d3)));
                int[] tn = new int[234];
                char[] mb = new char[430]; for (int q = 0; q < mb.Length; q++) mb[q] = ' ';
                inf.GeneratorText.CopyTo(0, mb, 0, inf.GeneratorText.Length);
                new YAPING.Dsp.Msk144.GenMsk().genmsk(mb, tn, 0);
                int n0 = 0; for (int q = 0; q < (inf.Msk40 ? 40 : 144); q++) if (tn[q] == 0) n0++;
                // fase continua fra le trame (opzione): trama k = (-1)^(k*n0) * trama di MSHV
                var oc = Opz(c, true); oc.MskContinuousPhase = true;
                float[] yc = MsTxGen.Generate(c.M, c.S, c.Msg, 48000, 1500, 15, oc, out err);
                double d5 = MaxDiff(yc, i => r[i % r.Length] * (((i / r.Length) * n0) % 2 == 0 ? 1 : -1), 0, yc.Length);
                peggio = Math.Max(peggio, d5);
                Console.WriteLine($"{c.Nome}\t{c.Msg}\t{r.Length}\t{(lenOk ? "ok" : "DIVERSA")}\t{d1:E1}\t{d2:E1}\t{d3:E1} (12k)\ttoni 1000 Hz {n0}: fase fra trame {(n0 % 2 == 0 ? "continua" : "salto di pi")}, opz. fase continua {d5:E1}\t{inf.SentText}");
            }
            else
            {
                y = MsTxGen.Generate(c.M, c.S, c.Msg, 44100, 0, 30, o, out err, out inf);
                if (y == null) { Console.WriteLine(c.Nome + "\t" + c.Msg + "\tERRORE " + err); peggio = 1; continue; }
                double[] r = Ref(c.RefId, c.Msg);
                bool lenOk = r.Length == y.Length;
                double d1 = MaxDiff(y, i => r[i], 0, Math.Min(y.Length, r.Length));
                float[] ya = MsTxGen.Generate(c.M, c.S, c.Msg, 44100, 0, 30, Opz(c, true, false), out err);
                double d2 = MaxDiff(ya, i => r[i], 0, Math.Min(ya.Length, r.Length));
                peggio = Math.Max(peggio, Math.Max(d1, d2));
                double[] r48 = Ref(100 + c.RefId, c.Msg);
                float[] y48 = MsTxGen.Generate(c.M, c.S, c.Msg, 48000, 0, 30, o, out err);
                double d3 = MaxDiff(y48, i => r48[i], 32, Math.Min(y48.Length, r48.Length) - 32, out int at3, out double rms3);
                double d4 = 0;
                for (int k = 0; 160 * k < y48.Length && 147 * k < r.Length; k++) d4 = Math.Max(d4, Math.Abs(y48[160 * k] - r[147 * k]));
                peggio = Math.Max(peggio, d4);
                Console.WriteLine($"{c.Nome}\t{c.Msg}\t{inf.WaveSamples}\t{(lenOk ? "ok" : "DIVERSA " + r.Length + "/" + y.Length)}\t{d1:E1}\t{d2:E1}\t{d3:E1} a {at3 / 48000.0:F4} s, rms {rms3:E1} (48k, rif. ricampionato); {d4:E1} (48k negli istanti comuni coi 44100){(r48.Length == y48.Length ? "" : " LUNG " + r48.Length + "/" + y48.Length)}\t{inf.SentText}{(inf.Warning != null ? "  [" + inf.Warning + "]" : "")}");
            }
        }
        Console.WriteLine("peggiore |d| (esatto e fase calcolata alla nativa, MSK 12k): " + peggio.ToString("E2"));
        // errori attesi
        foreach (var (m, msg) in new[] { (MsMode.MSK144, "HELLO WORLD THIS IS A LONG ONE"), (MsMode.MSK144, "<SM7XXX IC8TEM> R+05"),
                                         (MsMode.MSK144, "  "), (MsMode.JT6M, new string('A', 60)) })
        {
            var y = MsTxGen.Generate(m, 'A', msg, 48000, 1500, 15, new MsTxOptions(), out string err);
            Console.WriteLine($"errore atteso {m} «{msg}»: {(y == null ? err : "NESSUN ERRORE")}");
        }
        foreach (var (m, msg) in new[] { (MsMode.FSK441, "cq ic8tem jn70 ~%"), (MsMode.JTMS, "CQ IC8TEM, JN70"), (MsMode.ISCAT, "CQ IC8TEM JN70 $"), (MsMode.JT6M, "CQ IC8TEM JN70 @") })
        {
            MsTxGen.Generate(m, 'A', msg, 48000, 0, 30, new MsTxOptions(), out string err, out MsTxInfo inf);
            Console.WriteLine($"avviso {m} «{msg}»: inviato «{inf.SentText}» avviso: {inf.Warning ?? "-"}");
        }
        return peggio <= 1e-5 ? 0 : 1;
    }

    static int Rt(string dir)
    {
        Directory.CreateDirectory(dir);
        var rng = new Random(7);
        double Gauss() { double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }
        int ok = 0, tot = 0, obbl = 0;
        Console.WriteLine("prova\tmodo\tmessaggio\tdecodifiche\tesito\tmigliore");
        foreach (var c in Casi())
        {
            foreach (string tipo in new[] { "continuo", "ping" })
            {
                int period = c.M == MsMode.MSK144 ? 15 : 30;
                var o = Opz(c, false);
                float[] y = MsTxGen.Generate(c.M, c.S, c.Msg, 12000, 1500, period, o, out string err, out MsTxInfo inf);
                if (y == null) { Console.WriteLine($"{tipo}\t{c.Nome}\t{c.Msg}\tERRORE {err}"); tot++; continue; }
                short[] s = new short[y.Length];
                double amp = tipo == "continuo" ? 600 : 3000;
                for (int i = 0; i < y.Length; i++)
                {
                    double t = i / 12000.0, env = 1;
                    if (tipo == "ping") { env = 0; foreach (double t0 in new[] { 3.1, 9.7 }) if (t >= t0) env += Math.Exp(-(t - t0) / 0.6); }
                    double v = amp * env * y[i] + 300 * Gauss();
                    s[i] = (short)Math.Max(-32767, Math.Min(32767, Math.Round(v)));
                }
                string name = Path.Combine(dir, $"{c.Nome.Replace(' ', '_')}_{tot:D3}_{tipo}.wav");
                Wav.Write(name, s, 12000);
                IMsDecoder d = MsDecoders.Create(c.M);
                var dop = new MsDecodeOptions
                {
                    Period = period, IscatSubmode = c.S, MskShort = inf.Msk40, Time = "120000",
                    // chi riceve e' SM7XXX (o IC8TEM): ordine dei nominativi come nel messaggio
                    MyCall = "SM7XXX", HisCall = "IC8TEM"
                };
                if (d is YAPING.Dsp.Msk144.Msk144Decoder mk) mk.ShortMessages = inf.Msk40;   // come src/Ping/RxEngine.cs
                var res = d.Decode(Wav.ReadForDecoder(name, d.SampleRate), dop);
                string want = Norm(inf.SentText);
                string best = "";
                bool pieno = false;
                // il testo e' la colonna piu' lunga della riga (le colonne cambiano da modo a modo)
                foreach (var r in res)
                {
                    foreach (string col in r.Columns ?? new string[0])
                    {
                        string g = Norm(col);
                        if (g.Length < 2) continue;
                        if (Match(g, want)) { pieno = true; best = col; break; }
                        if (g.Length > Norm(best).Length) best = col;
                    }
                    if (pieno) break;
                }
                tot++;
                if (pieno) ok++;
                Console.WriteLine($"{tipo}\t{c.Nome}\t{c.Msg}\t{res.Count}\t{(pieno ? "OK" : (Richiesta(c.M, tipo, inf) ? "NO" : "no (atteso)"))}\t{best.Trim().Replace("\n", " / ")}");
                if (!pieno && Richiesta(c.M, tipo, inf)) obbl++;
            }
        }
        Console.WriteLine($"decodificati {ok}/{tot}; mancati fra quelli richiesti: {obbl}");
        return obbl == 0 ? 0 : 1;
    }

    // FSK441 e JTMS cercano i ping: un segnale fisso per tutto il periodo non e' un ping (anche in MSHV).
    // ISCAT e JT6M mediano sul periodo: con due ping brevi e forti il messaggio intero puo' non uscire.
    // MSK40 con rapporto senza R: il decoder di MSHV lo scarta (nrxrpt >= 7), anche quello di YA-PING.
    static bool Richiesta(MsMode m, string tipo, MsTxInfo inf) => !(inf.Msk40 && inf.Warning != null) && (tipo == "continuo" ? (m != MsMode.FSK441 && m != MsMode.JTMS) : (m != MsMode.ISCAT && m != MsMode.JT6M));

    static string Norm(string s)
    {
        s = (s ?? "").ToUpperInvariant().Replace('_', ' ').Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s;
    }

    // il testo decodificato deve contenere il messaggio intero (i modi vecchi lo ripetono: si accetta anche a cavallo)
    static bool Match(string got, string want)
    {
        if (got == want || got.Contains(want)) return true;
        string w = want.Replace(" ", "");
        string g = got.Replace(" ", "");
        return ContainsCyclic(g, w);
    }

    static bool ContainsCyclic(string g, string w)
    {
        // w deve comparire come sottostringa di g (spazi tolti) o in una rotazione di w ripetuta dentro g
        if (g.Contains(w)) return true;
        string ww = w + w;
        for (int k = 1; k < w.Length; k++) if (g.Contains(ww.Substring(k, w.Length))) return true;
        return false;
    }

    static int WavOut(string[] a)
    {
        string[] ms = a[1].Split(':');
        MsMode m = (MsMode)Enum.Parse(typeof(MsMode), ms[0], true);
        char sub = ms.Length > 1 ? ms[1][0] : 'A';
        int rate = a.Length > 4 ? int.Parse(a[4]) : 48000;
        double per = a.Length > 5 ? double.Parse(a[5], System.Globalization.CultureInfo.InvariantCulture) : 30;
        float[] y = MsTxGen.Generate(m, sub, a[2], rate, 1500, per, new MsTxOptions(), out string err, out MsTxInfo inf);
        if (y == null) { Console.Error.WriteLine(err); return 1; }
        Wav.Write(a[3], y.Select(v => (short)Math.Round(v * 32000)).ToArray(), rate);
        Console.WriteLine($"inviato «{inf.SentText}» generatore «{inf.GeneratorText}» onda {inf.WaveSamples} campioni a {inf.NativeRate} Hz {(inf.Warning ?? "")}");
        return 0;
    }

    static int Main(string[] a)
    {
        if (a.Length >= 1 && a[0] == "cmp") return Cmp();
        if (a.Length >= 1 && a[0] == "rt") return Rt(a.Length > 1 ? a[1] : Path.Combine(Tmp, "provatx_wav"));
        if (a.Length >= 4 && a[0] == "wav") return WavOut(a);
        Console.Error.WriteLine("uso: ProvaTx cmp | rt [cartella] | wav MODO[:A|B] \"messaggio\" file.wav [rate] [periodo]");
        return 2;
    }
}
