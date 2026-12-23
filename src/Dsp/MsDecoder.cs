// YA-PING - interfaccia comune dei decoder meteor scatter (MSK144, FSK441, JTMS, ISCAT, JT6M)
// Licenza GNU GPL v3 o successiva. I decoder sono portati in C# da MSHV (Hrisimir Hristov LZ2HV, GPLv3) come si trova in
// NBMODES-IC8TEM (mshv/HvDecoderMs, con le modifiche IC8TEM).
using System.Collections.Generic;

namespace YAPING.Dsp
{
    public enum MsMode { MSK144, FSK441, JTMS, ISCAT, JT6M }

    /// <summary>Opzioni di una decodifica (equivalenti ai Set... di DecoderMs di MSHV).</summary>
    public sealed class MsDecodeOptions
    {
        public string Time = "000000";      // ora UTC del periodo (hhmmss), prima colonna delle righe come in MSHV
        public string MyCall = "", HisCall = "", MyGrid = "", HisGrid = "";
        public int DfTolerance = 400;       // Hz (MSHV SetDfSdb)
        public int MinSigDb = 1;            // soglia "S dB" di MSHV (SetDfSdb)
        public double RxFreq = 1500;        // Hz, frequenza di ricezione (MSK144)
        public int MskNoiseBlanker = 0;     // MSK144: 0 niente, 1 impulsi (stile NB2), 2 predizione lineare, 3 limitatore con fase
        public bool MskZap = false;         // MSK144: notch delle portanti
        public bool Zap = false;            // FSK441/JTMS/ISCAT/JT6M: ZAP delle portanti di MSHV (bzap)
        public int Deep = 1;                // profondita' (MSHV SetDecoderDeep)
        public int Period = 30;             // durata del periodo in secondi
        public char IscatSubmode = 'A';     // ISCAT-A (MSHV modo 4) o ISCAT-B (MSHV modo 5)
        public MsDecodeOptions Clone() => (MsDecodeOptions)MemberwiseClone();
        public bool MskShort, MskSwl;       // MSK144: messaggi brevi MSK40 («Sh») e ascolto dei QSO altrui («SWL»), come MSHV
    }

    /// <summary>Una riga di decodifica: le colonne sono quelle della QStringList emessa da MSHV (EmitDecodetText).</summary>
    public sealed class MsDecode
    {
        public string[] Columns;
        public string Message => Columns != null && Columns.Length > 0 ? Columns[Columns.Length - 1] : "";
        public override string ToString() => string.Join(" | ", Columns ?? new string[0]);
    }

    public interface IMsDecoder
    {
        MsMode Mode { get; }
        /// <summary>Frequenza di campionamento attesa: 12000 Hz per MSK144, 11025 Hz per gli altri modi (come MSHV).</summary>
        int SampleRate { get; }
        /// <summary>Decodifica un periodo intero. samples: campioni a 16 bit (come int) alla SampleRate.</summary>
        List<MsDecode> Decode(int[] samples, MsDecodeOptions options);
    }
}
