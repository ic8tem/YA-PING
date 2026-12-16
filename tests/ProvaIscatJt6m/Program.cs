// YA-PING - prova dei decoder ISCAT e JT6M: stampa «FILE<TAB>colonne | ...» come tools/mshv_ms/ms_ndecode.cpp di NBMODES.
// Licenza GNU GPL v3 o successiva.
// Variabili: NBM_SDB, NBM_DFTOL (SetDfSdb), NBM_ISCAT=B (ISCAT-B), NBM_NORM=1 (livello JT6M di NBMODES), NBM_ZAP=1 (SetZap).
using System;
using YAPING.Dsp;
using YAPING.Dsp.IscatJt6m;

static class Prova
{
    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("uso: ProvaIscatJt6m <ISCAT|JT6M> file.wav ..."); return 2; }
        MsMode m = (MsMode)Enum.Parse(typeof(MsMode), a[0], true);
        var opt = new MsDecodeOptions();
        string e;
        if ((e = Environment.GetEnvironmentVariable("NBM_SDB")) != null) opt.MinSigDb = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_DFTOL")) != null) opt.DfTolerance = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_ISCAT")) != null) opt.IscatSubmode = char.ToUpperInvariant(e[0]);
        if (Environment.GetEnvironmentVariable("NBM_ZAP") != null) opt.Zap = true;
        bool norm = Environment.GetEnvironmentVariable("NBM_NORM") != null;
        opt.Time = "120000";
        IMsDecoder d = m == MsMode.ISCAT ? new IscatDecoder() : m == MsMode.JT6M ? new Jt6mDecoder() : null;
        if (d == null) { Console.Error.WriteLine("solo ISCAT o JT6M"); return 2; }
        for (int i = 1; i < a.Length; i++)
        {
            int[] s = Wav.ReadForDecoder(a[i], d.SampleRate);
            if (norm) Jt6mLevel.Normalize(s);
            Console.WriteLine(a[i] + "\t#");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r in d.Decode(s, opt)) Console.WriteLine(a[i] + "\t" + r);
            Console.Error.WriteLine(a[i] + ": " + sw.ElapsedMilliseconds + " ms");
        }
        return 0;
    }
}
