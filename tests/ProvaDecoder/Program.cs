// YA-PING - prova dei decoder: stampa «FILE<TAB>colonne | ...» come tools/mshv_ms/ms_ndecode.cpp di NBMODES
using System;
using System.IO;
using YAPING.Dsp;

static class Prova
{
    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("uso: ProvaDecoder <MSK144|FSK441|JTMS|ISCAT|JT6M> file.wav ..."); return 2; }
        MsMode m = (MsMode)Enum.Parse(typeof(MsMode), a[0], true);
        var opt = new MsDecodeOptions();
        string e;
        if ((e = Environment.GetEnvironmentVariable("NBM_SDB")) != null) opt.MinSigDb = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_DFTOL")) != null) opt.DfTolerance = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_MSKNB")) != null) opt.MskNoiseBlanker = int.Parse(e);
        if (Environment.GetEnvironmentVariable("NBM_MSKZAP") != null) opt.MskZap = true;
        opt.Time = "120000";
        IMsDecoder d = MsDecoders.Create(m);
        for (int i = 1; i < a.Length; i++)
        {
            int[] s = Wav.ReadForDecoder(a[i], d.SampleRate);
            Console.WriteLine(a[i] + "\t#");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r in d.Decode(s, opt)) Console.WriteLine(a[i] + "\t" + r);
            Console.Error.WriteLine(a[i] + ": " + sw.ElapsedMilliseconds + " ms");
        }
        return 0;
    }
}
