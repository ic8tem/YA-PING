// YA-PING - bande, modi e frequenze di serie (foglio «European suggested frequencies for weak signal digital modes», 3ª versione,
// 20/3/2025, scelto da IC8TEM il 13/12/2026). Le caselle vuote le scrive l'utente in Opzioni > Modi e frequenze.
// Licenza GNU GPL v3 o successiva.
using System.Collections.Generic;
using System.Globalization;
using YAPING.Dsp;

namespace YAPING
{
    public static class Bands
    {
        public static readonly int[] Mhz = { 28, 40, 50, 70, 144, 222, 432 };
        public static readonly MsMode[] Modes = { MsMode.MSK144, MsMode.FSK441, MsMode.JTMS, MsMode.ISCAT, MsMode.JT6M };

        // trasmissione spenta di serie su 40, 70 e 222 MHz (IC8TEM, 13/12): la accende l'utente
        public static bool TxDefault(int mhz) => mhz != 40 && mhz != 70 && mhz != 222;

        /// <summary>Frequenza di serie in MHz, 0 se il foglio non la indica.</summary>
        public static double DefaultFreq(int mhz, MsMode m, bool italia)
        {
            switch (mhz)
            {
                case 50:
                    if (m == MsMode.MSK144) return 50.280;
                    if (m == MsMode.FSK441) return 50.270;
                    if (m == MsMode.JT6M) return 50.230;
                    break;
                case 70:
                    if (m == MsMode.MSK144) return italia ? 70.210 : 70.174;
                    break;
                case 144:
                    if (m == MsMode.MSK144) return 144.360;
                    if (m == MsMode.FSK441) return 144.370;
                    break;
                case 432:
                    if (m == MsMode.FSK441) return 432.370;
                    break;
            }
            return 0;
        }

        /// <summary>Durata di serie del periodo in secondi (foglio: MSK144 15 s a 50 MHz, 30 s a 144 MHz).</summary>
        public static int DefaultPeriod(int mhz, MsMode m)
        {
            if (m == MsMode.MSK144) return mhz <= 70 ? 15 : 30;
            if (m == MsMode.FSK441) return mhz <= 70 ? 15 : 30;
            return 30;
        }

        public static string Key(int mhz, MsMode m) => "freq_" + mhz.ToString(CultureInfo.InvariantCulture) + "_" + m;
    }
}
