// YA-PING - fabbrica dei decoder. Licenza GNU GPL v3 o successiva.
using System;

namespace YAPING.Dsp
{
    public static class MsDecoders
    {
        static readonly string[] Types =
        {
            "YAPING.Dsp.Msk144.Msk144Decoder", "YAPING.Dsp.MsOld.Fsk441Decoder", "YAPING.Dsp.MsOld.JtmsDecoder",
            "YAPING.Dsp.IscatJt6m.IscatDecoder", "YAPING.Dsp.IscatJt6m.Jt6mDecoder"
        };

        /// <summary>Decoder del modo; null se nella compilazione manca (prove della sola interfaccia).</summary>
        public static IMsDecoder Create(MsMode m)
        {
            Type t = typeof(MsDecoders).Assembly.GetType(Types[(int)m]);
            return t == null ? null : (IMsDecoder)Activator.CreateInstance(t);
        }
    }
}
