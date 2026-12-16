// YA-PING - decoder FSK441 e JTMS: porting in C# di decoderms.cpp, decoderfsk441.cpp e decoderjtms.cpp di MSHV
// (Hrisimir Hristov LZ2HV, GPLv3), dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
using System.Collections.Generic;

namespace YAPING.Dsp.MsOld
{
    /// <summary>FSK441 (modo 2 di MSHV), campioni a 11025 Hz.</summary>
    public sealed class Fsk441Decoder : IMsDecoder
    {
        readonly MsOldCore core = new MsOldCore(2);
        public MsMode Mode => MsMode.FSK441;
        public int SampleRate => 11025;

        /// <summary>IC8TEM (voce 110): testo parziale dei ping corti (larghezza minima 20 ms, soglie del clic fino a 0,12 s).
        /// Spento come in MSHV.</summary>
        public bool PartialPings { get; set; }

        /// <summary>IC8TEM (voce 150): somma dei ping deboli del periodo (righe con colonna 8 = "a"). Acceso come in NBMODES.</summary>
        public bool Accumulate { get; set; } = true;

        public List<MsDecode> Decode(int[] samples, MsDecodeOptions options)
        {
            lock (core)
            {
                core.nbm_fsk_partial = PartialPings;
                core.nbm_fsk_min_width_ms = PartialPings ? 20 : 40;
                core.nbm_fsk_partial_max_s = 0.12;
                core.nbm_fsk_accum = Accumulate;
                return core.Decode(samples, options ?? new MsDecodeOptions());
            }
        }
    }

    /// <summary>JTMS (modo 1 di MSHV), campioni a 11025 Hz.</summary>
    public sealed class JtmsDecoder : IMsDecoder
    {
        readonly MsOldCore core = new MsOldCore(1);
        public MsMode Mode => MsMode.JTMS;
        public int SampleRate => 11025;

        public List<MsDecode> Decode(int[] samples, MsDecodeOptions options)
        {
            lock (core) return core.Decode(samples, options ?? new MsDecodeOptions());
        }
    }
}
