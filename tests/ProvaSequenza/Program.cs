// YA-PING - prove di macro e sequenza (casi di tests/unit/common/test_nbm_fsk441_seq.cpp di NBMODES) e addestramento della
// rete dei messaggi. Licenza GNU GPL v3 o successiva.
//  unita                          : prove della logica
//  dati SEME SECONDI file.tsv     : segnale di MsTxGen + ping e rumore simulati -> decoder veri -> righe con la risposta giusta
//  testo SEME N file.tsv         : N righe rovinate lettera per lettera (solo per addestrare, mai per la verifica)
//  addestra pesi.cs file.tsv ...  : addestra e scrive src/Seq/MsgNetWeights.cs
//  verifica file.tsv ...          : regole da sole contro regole + rete, su dati non usati per addestrare
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using YAPING.Dsp;
using YAPING.Dsp.Tx;
using YAPING.Seq;

static class Prova
{
    static int Main(string[] a)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        switch (a.Length > 0 ? a[0] : "unita")
        {
            case "unita": return Unita();
            case "dati": Dati(int.Parse(a[1]), double.Parse(a[2]), a[3]); return 0;
            case "testo": Testo(int.Parse(a[1]), int.Parse(a[2]), a[3]); return 0;
            case "addestra": Addestra(a[1], a.Skip(2)); return 0;
            case "verifica": Verifica(a.Skip(1)); return 0;
        }
        return 2;
    }

    // ------------------------------------------------------------------ prove della logica
    static int no, ok;
    static void Eq<T>(string n, T v, T att) { if (EqualityComparer<T>.Default.Equals(v, att)) ok++; else { no++; Console.WriteLine("NO  " + n + ": «" + v + "» invece di «" + att + "»"); } }

    static int Unita()
    {
        const string I = "IC8TEM", H = "OH5K"; const MacroKind R = MacroKind.Report, G = MacroKind.Grid, C = MacroKind.Contest;
        Step N(int c, string t, string h = H, MacroKind k = R, string my = I) => MsSeq.Next(c, t, my, h, k);
        void P(int c, string t, int ntx, bool done = false, bool stop = false, string h = H, MacroKind k = R) { var s = N(c, t, h, k); Eq("Tx" + c + " «" + t + "»", (s.Ntx, s.QsoDone, s.StopTx), (ntx, done, stop)); }
        // macro di serie ed espansione come MSHV
        Eq("serie A R1", string.Join("|", MsMacros.DefaultA(0, R)), "%T %M|%T %M %R %R|%T %M R%R R%R|RRRR RRRR %M|73 %M|CQ %M|CQ %QRG %M");
        Eq("serie A R2", MsMacros.DefaultA(1, R)[2], "R%R"); Eq("serie A R3", MsMacros.DefaultA(2, R)[3], "RRR");
        Eq("griglia R1", MsMacros.DefaultA(0, G)[2], "%T %M RR %G4"); Eq("contest", MsMacros.DefaultA(2, C)[1], "%T %M %R %N %G6"); Eq("serie B", MsMacros.DefaultB()[3], "%T %M RR73");
        var f = new MacroFields { MyCall = I, HisCall = "lz2hv/p", Report = "27", MyGrid = "JN70CN", Qrg = "370", Serial = "001" };
        Eq("e1", MsSeq.Expand("%T %M %R %R", f), "LZ2HV/P IC8TEM 27 27"); Eq("e2", MsSeq.Expand("%T %M R%R R%R", f), "LZ2HV/P IC8TEM R27 R27");
        Eq("e3", MsSeq.Expand("CQ %QRG %M", f), "CQ 370 IC8TEM"); Eq("e4", MsSeq.Expand("%T %M %R %N %G6", f), "LZ2HV/P IC8TEM 27 001 JN70CN");
        Eq("e5", MsSeq.Expand("%O %SO %H %SH", f), "TEM 8TEM HV/P 2HV/P"); f.HisCall = "OE/LZ2HV"; Eq("e6", MsSeq.Expand("%H", f), "HV");
        f.Grid6 = false; Eq("e7", MsSeq.Expand("%G6", f), "JN70"); f.HisCall = ""; Eq("e8", MsSeq.Expand("%T %M", f), ""); Eq("e9", MsSeq.Expand("%SH", f), ""); Eq("e10", MsSeq.Expand("CQ %M", f), "CQ IC8TEM");
        var m = new MsMacros { Kind = C, Rsq = "559", Serial = 7, A = MsMacros.DefaultA(0, C), B = MsMacros.DefaultB() };
        var fc = MsSeq.Fields(m, true, I, H, "JN70CN", "27", 144.370); Eq("contest Tx2", MsSeq.Expand(m.A[1], fc), "OH5K IC8TEM 559 007 JN70CN"); Eq("QRG", fc.Qrg, "370");
        Eq("serie B rapporto", MsSeq.Fields(m, false, I, H, "JN70CN", "+02", 144.360).Report, "+02");
        // salva e rilegge
        var ini = new Dictionary<string, string>(); m.A[4] = "tnx 73 %m"; m.Region = 1; m.Save((k, v) => ini[k] = v);
        var m2 = MsMacros.Load(k => ini.TryGetValue(k, out string v) ? v : ""); Eq("riletta", m2.A[4], "TNX 73 %M"); Eq("di serie resta vuota", ini["macro_a1"], ""); Eq("num", m2.Serial, 7); Eq("tipo", m2.Kind, C);
        ini["macro_rsq"] = "609"; ini["macro_qrg"] = "37"; m2 = MsMacros.Load(k => ini.TryGetValue(k, out string v) ? v : ""); Eq("rsq", m2.Rsq, "599"); Eq("qrg", m2.Qrg, "");
        Eq("vuoto", string.Join("|", MsMacros.Load(k => null).A), string.Join("|", MsMacros.DefaultA(0, R)));
        Eq("clean", MsSeq.Clean("cq  ic8tem <jn70> +5"), "CQ IC8TEM JN70 5"); Eq("iscat", MsSeq.CleanTx("CQ IC8TEM/P JN70-1?", true), "CQ IC8TEM/P JN70-1?"); Eq("jt6m", MsSeq.CleanTx("A,B#C$-", false), "A,B#C$");
        // sequenza
        P(6, "IC8TEM OH5K IC8TEM OH5K", 2, h: ""); Eq("chi risponde", N(6, "IC8TEM OH5K IC8TEM OH5K", "").HisCall, H);
        P(2, "IC8TEM OH5K R27 R27", 4); Eq("rapporto", N(2, "IC8TEM OH5K R27 R27").ReportRcvd, "27"); P(4, "73 73 73", 0, true, true);
        P(1, "IC8TEM OH5K 26 IC8TEM OH5K 26", 3); P(3, "RRR RRR RR", 5, true); P(5, "RRR", 0); P(6, "IC8TEM OH5K 37", 3, h: ""); P(6, "IC8TEM OH5K R28", 4, h: "");
        P(1, "IC8TEM OH5K", 2); P(1, "IC8TEM OH5K R27", 4); P(1, "CQ OH5K", 0); P(1, "27 27", 0);
        P(2, "R26", 4); P(2, "IC8TEM OH5K 27", 3); P(2, "27", 0); P(2, "RRRR", 5, true); P(3, "73", 0); P(3, "OH5K 73", 5, true); P(3, "IC8TEM OH5K R26", 4); P(3, "IC8TEM OH5K 26", 0);
        P(4, "RRR", 5, true); P(4, "R27", 0); P(2, "IC8TEM DL5WP R26", 0); P(6, "DL5WP OH5K 26", 0, h: ""); P(6, "CQ OH5K", 0, h: ""); P(6, "RRR 73", 0, h: "");
        P(3, "RRRR RRRR OH5K", 5, true); P(4, "73 OH5K 73 OH5K", 0, true, true); P(3, "IC8TEM OH5K RR73", 5, true); P(4, "IC8TEM OH5K RR73", 0, true, true);
        Eq("/P", MsSeq.Next(1, "IC8TEM OH5K 26", "IC8TEM/P", "OH5K/P", R).Ntx, 3);
        P(1, "IC8TEM OH5K KP20", 3, k: G); P(2, "IC8TEM OH5K RR KP20", 4, k: G); P(2, "RR KP20 RR KP20", 4, k: G); P(1, "CQ OH5K KP20", 0, k: G); P(1, "IC8TEM OH5K KP20", 2);
        P(1, "IC8TEM OH5K 559 012 KP20AB", 3, k: C); P(2, "IC8TEM OH5K R559 012 KP20AB", 4, k: C); Eq("266", MsSeq.Parse("IC8TEM OH5K 266", I, H, R).Report, "");
        Eq("CQ 155", MsSeq.Parse("CQ 155 OH5K", I, "", C).Report, "");
        foreach (var (t, c, n) in new[] { ("CQ OH5K", H, 1), ("CQ 370 OH5K", H, 1), ("DL5WP OH5K 27", H, 1), ("IC8TEM OH5K 26", H, 3), ("RRR 73", "", 0), ("! Q1OH5K CQ OH5K CQ OH5K CQ OH5K CQ", H, 1), ("XJ8 DL5WP OH5K 27 DL5WP OH5K 27 DL5WP OH", H, 1), ("CQ DX OH5K", H, 1) })
        { var s = MsSeq.Pick(t, I, R); Eq("clic «" + t + "»", (s.HisCall, s.Ntx), (c, n)); }
        // rapporto dal testo rovinato
        Eq("cifre", MsSeq.ReadReport("IC8T?M OH5K 27 2", false, false), "27"); Eq("con R", MsSeq.ReadReport("OH5K R27 27", true, false), "27"); Eq("pari", MsSeq.ReadReport("26 27", false, false), ""); Eq("nel nominativo", MsSeq.ReadReport("DL27AB", false, false), "");
        // regole + rete
        if (MsgNet.Trained)
        {
            Step D(int c, string t, MsMode md = MsMode.FSK441) => MsSeq.Decide(c, t, I, H, R, md);
            Eq("rete: esatto uguale alle regole", D(1, "IC8TEM OH5K 26 26").Ntx, 3);
            Eq("rete: altro QSO", D(1, "DL5WP G4ABC 26 26").Any, false); Eq("rete: suo CQ", D(1, "CQ OH5K CQ OH5K").Any, false); Eq("rete: per me da un altro", D(2, "IC8TEM DL5WP R26").Any, false);
            Eq("rete: rumore", D(3, "X7. K2Q/ ?R 4Z").Any, false); Eq("rete: rapporto illeggibile", D(1, "IC8TEM OH5K 2? IC8TEM OH5K ?6").Ntx == 3, false);
            Eq("rete spenta", MsSeq.Decide(1, "IC8T.M OH5. 26 26", I, H, R, MsMode.FSK441, false).Any, false);
            foreach (var (c, t) in new[] { (1, "IC8T.M OH5. 26 26 IC8T.M OH5. 26 26"), (2, "IC8TE. O?5K R27 R27 IC8.EM"), (3, "RRR. RRR. OH5K R.RR RRRR O"), (4, "7. OH5K 73.OH5K 7. OH5K") })
            { var s = D(c, t); Console.WriteLine("esempio Tx" + c + " «" + t + "» -> " + (s.Any ? s.Ntx != 0 ? "Tx" + s.Ntx : "fine" : "niente") + (s.FromNet ? " (rete)" : "") + " " + string.Format(s.Why, s.WhyArgs)); }
        }
        Console.WriteLine("unita: " + ok + " giuste, " + no + " sbagliate" + (MsgNet.Trained ? "" : " (rete non addestrata)"));
        return no == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ dati
    static readonly string[] Pre = { "I", "IK", "IZ", "IW", "IU", "IC", "DL", "DK", "DF", "DJ", "G", "GM", "GW", "M", "F", "ON", "PA", "PE", "SM", "SA", "OH", "OZ", "LA", "SP", "SQ", "OK", "OM", "HA", "S5", "9A", "YU", "YO", "LZ", "UA", "RA", "UR", "US", "EA", "CT", "HB", "OE", "ES", "YL", "LY", "EI", "TM", "K", "W", "N", "LX", "9H", "4O", "E7", "Z3" };
    static string Call(Random r)
    {
        string s = Pre[r.Next(Pre.Length)] + r.Next(10); int n = r.Next(10) < 7 ? 3 : r.Next(1, 3);
        for (int i = 0; i < n; i++) s += (char)('A' + r.Next(26));
        return s + (r.Next(25) == 0 ? "/P" : "");
    }
    static string Loc(Random r, int n) { string s = "" + (char)('I' + r.Next(4)) + (char)('L' + r.Next(6)) + r.Next(10) + r.Next(10); return n == 6 ? s + (char)('A' + r.Next(24)) + (char)('A' + r.Next(24)) : s; }
    static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>Un messaggio delle macro di MSHV, o della forma intera usata da altri programmi, di «da» per «a».</summary>
    static string Messaggio(Random r, int tx, MacroKind k, string da, string a)
    {
        string loc = Loc(r, 6), rep = "" + r.Next(2, 5) + r.Next(6, 10);
        if (r.Next(10) < 3 && k == MacroKind.Report) return tx == 1 && r.Next(2) == 0 ? a + " " + da + " " + loc.Substring(0, 4) : tx == 2 ? a + " " + da + " " + rep : tx == 3 ? a + " " + da + " R" + rep : tx == 4 ? a + " " + da + " RRR" : tx == 5 ? a + " " + da + " 73" : "CQ " + da + " " + loc.Substring(0, 4);
        var m = new MsMacros { Kind = k, Region = r.Next(3), Rsq = "" + r.Next(3, 6) + r.Next(1, 10) + "9", Serial = r.Next(1, 400) };
        return MsSeq.Expand(MsMacros.DefaultA(m.Region, k)[tx - 1], MsSeq.Fields(m, true, da, a, loc, rep, 0));
    }

    static void Caso(Random r, out string my, out string his, out MacroKind k, out string msg, out MsgKind lab)
    {
        my = Call(r); his = Call(r); string x = Call(r), y = Call(r); if (r.Next(8) == 0) x = Simile(r, his);
        k = r.Next(8) < 6 ? MacroKind.Report : r.Next(2) == 0 ? MacroKind.Grid : MacroKind.Contest;
        int tx = r.Next(1, 7), z = r.Next(4); bool altro = r.Next(3) == 0;
        msg = !altro ? Messaggio(r, tx, k, his, my) : z == 0 ? Messaggio(r, tx, k, x, my) : z == 1 ? Messaggio(r, tx < 6 ? tx : 2, k, his, x) : Messaggio(r, tx, k, x, y);
        // i messaggi senza nominativi (RRR, 73, R27) valgono per quello che dicono, di chiunque siano
        bool nudo = !msg.Split(' ').Any(MsSeq.LooksLikeCall);
        lab = altro && !nudo ? MsgKind.Other : Tipo(tx, k, msg);
    }

    static void Testo(int seme, int n, string file)
    {
        var r = new Random(seme); const string Al = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ .,/?#$     "; using var o = new StreamWriter(file);
        for (int q = 0; q < n; q++)
        {
            Caso(r, out string my, out string his, out MacroKind k, out string msg, out MsgKind lab); var md = (new[] { MsMode.FSK441, MsMode.JTMS, MsMode.ISCAT, MsMode.JT6M })[r.Next(4)];
            string cyc = string.Join(" ", Enumerable.Repeat(msg, 2 + 160 / (msg.Length + 1))); int len = md == MsMode.JT6M ? r.Next(10, 110) : r.Next(4, 46);
            double e = 0.4 * r.NextDouble() * r.NextDouble(); var b = new StringBuilder(); bool rumore = r.Next(12) == 0;
            int a = md == MsMode.ISCAT ? 0 : r.Next(msg.Length + 1); if (md == MsMode.ISCAT) len = msg.Length;
            for (int i = r.Next(9); i > 0 && md != MsMode.ISCAT; i--) b.Append(Al[r.Next(Al.Length)]);
            for (int i = 0; i < len; i++) b.Append(rumore || r.NextDouble() < e ? Al[r.Next(Al.Length)] : cyc[a + i]);
            for (int i = r.Next(9); i > 0 && md != MsMode.ISCAT; i--) b.Append(Al[r.Next(Al.Length)]);
            string t = b.ToString().Trim(); if (MsSeq.Clean(t).Length < 2) continue;
            bool vera = !rumore && MsgNet.Like(MsSeq.Clean(t), cyc) >= 0.45;
            o.WriteLine(string.Join("\t", md, (int)k, my, his, (int)(vera ? lab : MsgKind.Other), vera ? msg : "-", t));
        }
    }

    static void Dati(int seme, double secondi, string file)
    {
        var r = new Random(seme); var sw = Stopwatch.StartNew(); int per = 0, righe = 0;
        var dec = new Dictionary<MsMode, IMsDecoder>(); foreach (var m in new[] { MsMode.FSK441, MsMode.JTMS, MsMode.ISCAT, MsMode.JT6M }) dec[m] = MsDecoders.Create(m);
        using var o = new StreamWriter(file);
        while (sw.Elapsed.TotalSeconds < secondi)
        {
            int q = r.Next(20); MsMode md = q < 8 ? MsMode.FSK441 : q < 14 ? MsMode.JTMS : q < 17 ? MsMode.ISCAT : MsMode.JT6M; char sub = r.Next(2) == 0 ? 'A' : 'B';
            Caso(r, out string my, out string his, out MacroKind k, out string msg, out MsgKind lab);
            float[] s = MsTxGen.Generate(md, sub, msg, 11025, 0, 15, new MsTxOptions { StartDelaySec = 0, StopBeforeEndSec = 0 }, out string err);
            if (s == null) continue;
            var env = new double[s.Length]; double pn = Math.Sqrt(2 * 2500 / 5512.5) * 300;
            if (md == MsMode.ISCAT) { double g = pn * Math.Pow(10, (-22 + 9 * r.NextDouble()) / 20); for (int i = 0; i < env.Length; i++) env[i] = g; }
            else
            {
                int np = r.Next(2, 6);
                for (int p = 0; p < np; p++)
                {
                    double t0 = 0.3 + r.NextDouble() * 13, dur = md == MsMode.JT6M ? 0.8 + 4 * r.NextDouble() : 0.1 + 1.2 * r.NextDouble() * r.NextDouble();
                    double g = pn * Math.Pow(10, (md == MsMode.JT6M ? -14 + 11 * r.NextDouble() : 0 + 11 * r.NextDouble()) / 20);
                    for (int i = Math.Max(0, (int)(t0 * 11025)); i < env.Length; i++) { double t = i / 11025.0 - t0; if (t > 3 * dur) break; env[i] = Math.Max(env[i], g * Math.Min(1, t / 0.02) * Math.Exp(-t / dur)); }
                }
            }
            var raw = new int[s.Length]; for (int i = 0; i < raw.Length; i++) raw[i] = (int)Math.Max(-32000, Math.Min(32000, s[i] * env[i] + 300 * Gauss(r)));
            if (md == MsMode.JT6M) YAPING.Dsp.IscatJt6m.Jt6mLevel.Normalize(raw);
            per++;
            string cyc = string.Join(" ", Enumerable.Repeat(msg, 2 + 400 / (msg.Length + 1)));
            foreach (var d in dec[md].Decode(raw, new MsDecodeOptions { Period = 15, IscatSubmode = sub, MyCall = "", HisCall = "" }))
            {
                int c = md == MsMode.JT6M ? 5 : 6; if (d.Columns == null || d.Columns.Length <= c) continue;
                string t = (d.Columns[c] ?? "").Replace('\t', ' ').Replace('\n', ' ').Trim(); if (MsSeq.Clean(t).Length < 2) continue;
                // una riga di solo rumore non contiene il messaggio: «altro»
                bool vera = MsgNet.Like(MsSeq.Clean(t), cyc) >= 0.45;
                o.WriteLine(string.Join("\t", md, (int)k, my, his, (int)(vera ? lab : MsgKind.Other), vera ? msg : "-", t)); righe++;
            }
        }
        Console.WriteLine("seme " + seme + ": " + per + " periodi, " + righe + " righe");
    }

    /// <summary>Nominativo vicino al suo (una lettera cambiata): il caso piu' insidioso.</summary>
    static string Simile(Random r, string c) { var b = new StringBuilder(MsSeq.BaseCall(c)); b[b.Length - 1] = (char)('A' + (b[b.Length - 1] - 'A' + 1 + r.Next(24) + 26) % 26); return b.ToString(); }

    static MsgKind Tipo(int tx, MacroKind k, string msg)
    {
        string last = msg.Split(' ').Last();
        switch (tx)
        {
            case 1: return MsSeq.LooksLikeCall(last) ? MsgKind.Call : MsgKind.Grid;
            case 2: return k == MacroKind.Grid ? MsgKind.Grid : MsgKind.Report;
            case 3: return k == MacroKind.Grid ? MsgKind.RGrid : MsgKind.RReport;
            case 4: return MsgKind.Rrr;
            case 5: return MsgKind.S73;
            default: return MsgKind.Cq;
        }
    }

    sealed class Riga { public MsMode M; public MacroKind K; public string My, His, Msg, T; public int Lab; public double[] X; }
    static List<Riga> Leggi(IEnumerable<string> files) => files.SelectMany(File.ReadLines).Select(l => l.Split('\t')).Where(c => c.Length == 7)
        .Select(c => new Riga { M = Enum.Parse<MsMode>(c[0]), K = (MacroKind)int.Parse(c[1]), My = c[2], His = c[3], Lab = int.Parse(c[4]), Msg = c[5], T = c[6] }).ToList();

    // ------------------------------------------------------------------ addestramento (Adam, entropia incrociata)
    static void Addestra(string uscita, IEnumerable<string> files)
    {
        var d = Leggi(files); var r = new Random(7); int I = MsgNet.NIn, H = MsgNet.NHid, O = MsgNet.NOut;
        foreach (var e in d) e.X = MsgNet.Features(e.T, e.My, e.His, e.M);
        int np = I * H + H + H * O + O; var w = new double[np]; var g = new double[np]; var m1 = new double[np]; var m2 = new double[np];
        int b1 = I * H, w2 = b1 + H, b2 = w2 + H * O;
        for (int i = 0; i < b1; i++) w[i] = Gauss(r) / Math.Sqrt(I); for (int i = w2; i < b2; i++) w[i] = Gauss(r) / Math.Sqrt(H);
        long t = 0; var h = new double[H]; var y = new double[O]; var dh = new double[H]; const int epoche = 40;
        for (int ep = 0; ep < epoche; ep++)
        {
            for (int i = d.Count - 1; i > 0; i--) { int j = r.Next(i + 1); (d[i], d[j]) = (d[j], d[i]); }
            double lr = 0.004 * (1 - 0.95 * ep / epoche), loss = 0; int giusti = 0;
            for (int n = 0; n < d.Count; n += 64)
            {
                Array.Clear(g, 0, np); int e1 = Math.Min(d.Count, n + 64);
                for (int q = n; q < e1; q++)
                {
                    var x = d[q].X; double mx = -1e9, sum = 0;
                    for (int j = 0; j < H; j++) { double s = w[b1 + j]; for (int i = 0; i < I; i++) s += w[j * I + i] * x[i]; h[j] = Math.Tanh(s); dh[j] = 0; }
                    for (int j = 0; j < O; j++) { double s = w[b2 + j]; for (int i = 0; i < H; i++) s += w[w2 + j * H + i] * h[i]; y[j] = s; mx = Math.Max(mx, s); }
                    for (int j = 0; j < O; j++) sum += y[j] = Math.Exp(y[j] - mx);
                    int bj = 0; for (int j = 0; j < O; j++) { y[j] /= sum; if (y[j] > y[bj]) bj = j; }
                    if (bj == d[q].Lab) giusti++; loss -= Math.Log(Math.Max(1e-12, y[d[q].Lab]));
                    for (int j = 0; j < O; j++) { double z = y[j] - (j == d[q].Lab ? 1 : 0); g[b2 + j] += z; for (int i = 0; i < H; i++) { g[w2 + j * H + i] += z * h[i]; dh[i] += z * w[w2 + j * H + i]; } }
                    for (int j = 0; j < H; j++) { double z = dh[j] * (1 - h[j] * h[j]); g[b1 + j] += z; for (int i = 0; i < I; i++) g[j * I + i] += z * x[i]; }
                }
                t++; double c1 = 1 - Math.Pow(0.9, t), c2 = 1 - Math.Pow(0.999, t);
                for (int i = 0; i < np; i++) { double z = g[i] / (e1 - n) + 1e-5 * w[i]; m1[i] = 0.9 * m1[i] + 0.1 * z; m2[i] = 0.999 * m2[i] + 0.001 * z * z; w[i] -= lr * m1[i] / c1 / (Math.Sqrt(m2[i] / c2) + 1e-8); }
            }
            if (ep % 10 == 9) Console.WriteLine("epoca " + (ep + 1) + ": errore " + (loss / d.Count).ToString("F4") + ", giusti " + (100.0 * giusti / d.Count).ToString("F1") + "%");
        }
        string A(int a, int n) => "{" + string.Join(",", Enumerable.Range(a, n).Select(i => (i % 16 == 0 ? "\n            " : "") + ((float)w[i]).ToString("0.#####") + "f")) + "}";
        File.WriteAllText(uscita, "// YA-PING - pesi della rete dei messaggi, generati da tests/ProvaSequenza («addestra») su " + d.Count + " righe dei decoder veri\n// con segnale e rumore simulati. Non modificare a mano. Licenza GNU GPL v3 o successiva.\nnamespace YAPING.Seq\n{\n    public static partial class MsgNet\n    {\n        public static readonly bool Trained = true;\n        static readonly float[] W1 = " + A(0, b1) + ";\n        static readonly float[] B1 = " + A(b1, H) + ";\n        static readonly float[] W2 = " + A(w2, H * O) + ";\n        static readonly float[] B2 = " + A(b2, O) + ";\n    }\n}\n");
    }

    // ------------------------------------------------------------------ verifica: il messaggio successivo e' quello giusto?
    static void Verifica(IEnumerable<string> files)
    {
        var d = Leggi(files); int[][] cur = { new[] { 1, 2, 3, 4 }, new[] { 1 }, new[] { 1, 2 }, new[] { 1, 2, 3 }, new[] { 1, 2 }, new[] { 1, 2, 3 }, new[] { 2, 3, 4 }, new[] { 3, 4 }, new[] { 1 } };
        var sw = Stopwatch.StartNew(); foreach (var e in d) MsgNet.Classify(e.T, e.My, e.His, e.M);
        Console.WriteLine(d.Count + " righe, rete " + (sw.Elapsed.TotalMilliseconds / d.Count).ToString("F3") + " ms a riga");
        void Conta(string nome, Func<Riga, bool> filtro, Func<int, Riga, Step> f, bool esempi = false)
        {
            int att = 0, bene = 0, male = 0, fuori = 0, mancaPasso = 0, nAltro = 0, repMale = 0;
            foreach (var e in d.Where(filtro))
                foreach (int c in cur[e.Lab])
                {
                    // risposta giusta: quella delle regole sul messaggio intero, come trasmesso
                    var v = e.Lab == 0 ? new Step() : MsSeq.Next(c, e.Msg, e.My, e.His, e.K); var s = f(c, e);
                    if (v.Any) { att++; if (!s.Any) mancaPasso++; else if (s.Ntx == v.Ntx && s.StopTx == v.StopTx) { bene++; if (s.ReportRcvd != "" && v.ReportRcvd != "" && s.ReportRcvd != v.ReportRcvd) repMale++; } else male++; }
                    else { nAltro++; if (s.Any) { fuori++; if (esempi && fuori <= 12) Console.WriteLine("   falso Tx" + c + "->" + s.Ntx + (s.FromNet ? " rete " : " regole ") + e.M + " " + e.My + "/" + e.His + " «" + e.T + "» (" + e.Msg + ")"); } }
                }
            Console.WriteLine($"{nome,-26} passo giusto {bene,6}/{att} = {100.0 * bene / Math.Max(1, att),5:F1}%  passo diverso {male,4}  mossa senza motivo {fuori,4}/{nAltro} = {100.0 * fuori / Math.Max(1, nAltro),5:F2}%  cifre sbagliate {repMale}");
        }
        Conta("solo regole", e => true, (c, e) => MsSeq.Next(c, e.T, e.My, e.His, e.K));
        foreach (double v in new[] { 0.5, 0.7, 0.9, 0.97 }) Conta("solo veto della rete " + v, e => true, (c, e) => MsSeq.Decide(c, e.T, e.My, e.His, e.K, e.M, true, 2, v));
        foreach (double q in new[] { 0.6, 0.7, 0.8, 0.9, 0.95, 0.97, 0.99 }) Conta("rete, soglia " + q, e => true, (c, e) => MsSeq.Decide(c, e.T, e.My, e.His, e.K, e.M, true, q));
        foreach (var m in new[] { MsMode.FSK441, MsMode.JTMS, MsMode.ISCAT, MsMode.JT6M })
        { Conta(m + " regole", e => e.M == m, (c, e) => MsSeq.Next(c, e.T, e.My, e.His, e.K)); Conta(m + " con rete", e => e.M == m, (c, e) => MsSeq.Decide(c, e.T, e.My, e.His, e.K, e.M)); }
        Conta("con rete (esempi)", e => true, (c, e) => MsSeq.Decide(c, e.T, e.My, e.His, e.K, e.M), true);
    }
}
