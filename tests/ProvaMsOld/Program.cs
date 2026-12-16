// YA-PING - prova dei decoder FSK441/JTMS: stampa «FILE<TAB>colonne | ...» come tools/mshv_ms/ms_ndecode.cpp di NBMODES.
// NBM_SDB, NBM_DFTOL, NBM_ZAP=1 come la copia di ms_ndecode con SetZap. Licenza GNU GPL v3 o successiva.
using System;
using YAPING.Dsp;

static class ProvaMsOld
{
    static int Main(string[] a)
    {
        if (a.Length < 2) { Console.Error.WriteLine("uso: ProvaMsOld <FSK441|JTMS> file.wav ..."); return 2; }
        MsMode m = (MsMode)Enum.Parse(typeof(MsMode), a[0], true);
        var opt = new MsDecodeOptions();
        string e;
        if ((e = Environment.GetEnvironmentVariable("NBM_SDB")) != null) opt.MinSigDb = int.Parse(e);
        if ((e = Environment.GetEnvironmentVariable("NBM_DFTOL")) != null) opt.DfTolerance = int.Parse(e);
        if (Environment.GetEnvironmentVariable("NBM_ZAP") != null) opt.Zap = true;
        opt.Time = "120000";
        IMsDecoder d = m == MsMode.FSK441 ? new YAPING.Dsp.MsOld.Fsk441Decoder() : m == MsMode.JTMS ? new YAPING.Dsp.MsOld.JtmsDecoder() : null;
        if (d == null) { Console.Error.WriteLine("solo FSK441 o JTMS"); return 2; }
        if (d is YAPING.Dsp.MsOld.Fsk441Decoder fd)
        {
            fd.PartialPings = Environment.GetEnvironmentVariable("NBM_FSKPART") != null;
            fd.Accumulate = Environment.GetEnvironmentVariable("NBM_NOACCUM") == null;
        }
        if ((e = Environment.GetEnvironmentVariable("NBM_MY")) != null) { opt.MyCall = e; opt.HisCall = Environment.GetEnvironmentVariable("NBM_HIS") ?? ""; }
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
