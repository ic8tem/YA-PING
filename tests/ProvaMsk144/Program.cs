// YA-PING - prova del decoder MSK144: stampa «FILE<TAB>colonne | ...» come ms_ndecode di NBMODES.
// Variabili: NBM_DFTOL, NBM_MSKNB, NBM_MSKZAP, NBM_RXFREQ, NBM_SH=1 (messaggi brevi MSK40), NBM_SWL=1, NBM_MYCALL, NBM_HISCALL.
using System;
using YAPING.Dsp;
using YAPING.Dsp.Msk144;

static class ProvaMsk144
{
    static int Main(string[] a)
    {
        if (a.Length < 1) { Console.Error.WriteLine("uso: ProvaMsk144 file.wav ..."); return 2; }
        var opt = new MsDecodeOptions();
        string e;
        if ((e = Environment.GetEnvironmentVariable("NBM_DFTOL")) != null) opt.DfTolerance = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_MSKNB")) != null) opt.MskNoiseBlanker = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_MSKZAP")) != null && e != "0") opt.MskZap = true;
        if ((e = Environment.GetEnvironmentVariable("NBM_RXFREQ")) != null) opt.RxFreq = int.Parse(e);
        opt.MyCall = Environment.GetEnvironmentVariable("NBM_MYCALL") ?? "";
        opt.HisCall = Environment.GetEnvironmentVariable("NBM_HISCALL") ?? "";
        opt.Time = "120000";
        var d = new Msk144Decoder();
        d.ShortMessages = Environment.GetEnvironmentVariable("NBM_SH") == "1";
        d.Swl = Environment.GetEnvironmentVariable("NBM_SWL") == "1";
        long tot = 0;
        for (int i = 0; i < a.Length; i++)
        {
            int[] s = Wav.ReadForDecoder(a[i], d.SampleRate);
            Console.WriteLine(a[i] + "\t#");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r in d.Decode(s, opt)) Console.WriteLine(a[i] + "\t" + r);
            tot += sw.ElapsedMilliseconds;
            Console.Error.WriteLine(a[i] + ": " + sw.ElapsedMilliseconds + " ms");
        }
        Console.Error.WriteLine("totale: " + tot + " ms");
        return 0;
    }
}
