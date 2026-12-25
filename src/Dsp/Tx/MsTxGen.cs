// YA-PING - Licenza GNU GPL v3 o successiva.
// porting in C# di nbm_ms_txgen.cpp e genmesage_msk.cpp di MSHV (LZ2HV), copia NBMODES-IC8TEM.
// Da nbm_ms_txgen.cpp: genms, gen6m, gentone, geniscat, abc441, parte FSK di hvmsgen; da genmesage_msk.cpp la parte
// audio di GenMsk::genmsk; tempi del player da genmesage.cpp, genmesage_ms.cpp (hvmsgen), msplayerhv.cpp, main_ms.cpp
// di MSHV-IC8TEM. I toni di MSK144/MSK40 vengono da Msk144/GenMsk.cs (gia' portato).
//
// Come MSHV:
//  - FSK441, JTMS, ISCAT-A/B, JT6M nascono a 44100 Hz (koef 4), MSK144 a 48000 Hz (koef 4): a quelle frequenze l'onda
//    e' quella di MSHV campione per campione; alle altre si calcola la stessa fase continua negli istanti richiesti
//    (equivale a ricampionare l'onda di MSHV senza filtro).
//  - frequenze fisse: MSHV non usa la frequenza TX nei modi MS (hvmsgen ignora tx_freq). MSK144 1000/2000 Hz
//    (centro 1500), FSK441 882-2205 Hz, JTMS 1500 -/+ 344.5 Hz, ISCAT e JT6M dai loro toni.
//  - l'onda (una trama MSK144/MSK40, ~30 s per FSK441/JTMS/ISCAT, una ripetizione per JT6M) viene ripetuta dal
//    player per tutta la trasmissione (GenMessage::getblock_*: iwave_count torna a 0), senza rampe.
//  - l'audio parte 250 ms dopo l'inizio della TX (MsPlayerHV::xplaymessage, usleep(250000) nei modi MS) e la TX
//    si ferma 370 ms prima della fine del periodo (Main_Ms, stop_tx_befor_end).
// Non riprodotti: filtro HvRawFilter e volume del player (sono a valle dell'onda).
using System;
using System.Text;
using YAPING.Dsp.Msk144;

namespace YAPING.Dsp.Tx
{
    /// <summary>Opzioni del generatore TX. I valori predefiniti sono quelli di MSHV.</summary>
    public sealed class MsTxOptions
    {
        /// <summary>MSK144 «Sh»: i messaggi «HIS MY R+nn», «HIS MY RRR», «HIS MY RR73», «HIS MY 73» diventano MSK40
        /// «&lt;HIS MY&gt; rapporto» (macro TX3-TX5 di MSHV con Sh). Un messaggio gia' scritto «&lt;A B&gt; R+03» va in
        /// MSK40 sempre, come in MSHV.</summary>
        public bool MskShort = false;
        /// <summary>Nominativi per «Sh»: se non vuoti, il messaggio diventa MSK40 solo se i nominativi coincidono.</summary>
        public string MyCall = "", HisCall = "";
        /// <summary>Silenzio prima del segnale (MSHV: 0.25 s).</summary>
        public double StartDelaySec = 0.25;
        /// <summary>Silenzio alla fine del periodo (MSHV: la TX si ferma 0.37 s prima della fine).</summary>
        public double StopBeforeEndSec = 0.37;
        /// <summary>Rampa coseno all'inizio e alla fine del segnale (MSHV: nessuna, 0).</summary>
        public double RampSec = 0;
        /// <summary>MSK144 centrato su txAudioHz (toni txAudioHz -/+ 500 Hz) invece che su 1500 Hz fissi (MSHV: false).</summary>
        public bool MskFollowTxAudio = false;
        /// <summary>MSK144: la fase continua da una trama all'altra come in WSJT-X (MSHV: false, ogni trama riparte da
        /// fase 0, con un salto di 180 gradi quando i toni a 1000 Hz della trama sono dispari).</summary>
        public bool MskContinuousPhase = false;
        /// <summary>Alla frequenza nativa (44100 o 48000) usa il ciclo di MSHV (true) o il calcolo della fase (false).</summary>
        public bool ExactNative = true;
    }

    /// <summary>Notizie sul messaggio generato.</summary>
    public sealed class MsTxInfo
    {
        public string SentText = "";      // testo che il ricevitore dovrebbe leggere (MSK144: unpack77 come MSHV)
        public string GeneratorText = ""; // testo dato al generatore di MSHV (es. «<SM7XXX IC8TEM> R+03»)
        public string Warning;            // caratteri cambiati/tagliati (MSHV li cambia senza dire niente)
        public bool Msk40;                // MSK144 breve (Sh)
        public int NativeRate;            // 44100 o 48000
        public int WaveSamples;           // lunghezza dell'onda ripetuta, campioni a NativeRate
        public double WaveSec => NativeRate > 0 ? (double)WaveSamples / NativeRate : 0;
    }

    public static class MsTxGen
    {
        static readonly double twopi = 8.0 * Math.Atan(1.0);

        // ---- tabelle di config_msg_all.h
        static readonly int[] lookup_FSK441_TXRX =
        {
            13, 15, 17, 46, 47, 45, 44, 12, 11, 14, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 16, 48, 18, 19, 20, 21, 22, 23, 24, 25,
            26, 27, 15, 47, 30, 14, 16, 42, 46, 35, 36, 37, 21, 0, 11, 41, 10, 13, 43, 1, 2, 3, 4, 5, 6, 7, 8, 9, 49, 56,
            52, 55, 54, 12, 63, 17, 18, 19, 20, 44, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39,
            40, 41, 45, 63
        };
        const string c_FSK441_RX = " 123456789.,?/# $ABCD FGHIJKLMNOPQRSTUVWXY 0EZ*!";
        const string cc_JTMS_TX = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ./?-                 _     @";
        const string c_ISCAT_TX = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ /.?@-";
        const int nsync_tx = 4, nlen_tx = 2, ndat_tx = 18;

        // onda da ripetere: simboli con durata (campioni a Rate) e frequenza
        sealed class Plan
        {
            public int Rate;
            public bool Reset;       // JT6M: la fase riparte a ogni tono (gentone)
            public bool Wrap;        // MSK144: pha -= twopi
            public int[] Len;
            public double[] Freq;
            public int Total;
        }

        /// <summary>Tono singolo per «Accorda» (MSHV «@TUNE» = 1000 Hz, «@nnnn» = nnnn Hz).</summary>
        public static float[] Tune(double hz, int sampleRate, double seconds)
        {
            int n = Math.Max(0, (int)Math.Round(seconds * sampleRate));
            float[] y = new float[n];
            double dpha = twopi * hz / sampleRate;
            for (int i = 0; i < n; i++) y[i] = (float)Math.Sin(i * dpha);
            return y;
        }

        public static float[] Generate(MsMode mode, char iscatSubmode, string message, int sampleRate, double txAudioHz,
                                       double periodSec, MsTxOptions opt, out string error)
            => Generate(mode, iscatSubmode, message, sampleRate, txAudioHz, periodSec, opt, out error, out _);

        /// <summary>Onda TX di un periodo (ampiezza +-1, mono). null ed error se il messaggio non si puo' codificare.</summary>
        public static float[] Generate(MsMode mode, char iscatSubmode, string message, int sampleRate, double txAudioHz,
                                       double periodSec, MsTxOptions opt, out string error, out MsTxInfo info)
        {
            opt ??= new MsTxOptions();
            info = new MsTxInfo();
            error = null;
            if (sampleRate < 8000 || sampleRate > 192000) { error = "frequenza di campionamento non valida"; return null; }
            if (periodSec <= 0 || periodSec > 300) { error = "periodo non valido"; return null; }
            if (string.IsNullOrWhiteSpace(message)) { error = "messaggio vuoto"; return null; }
            Plan p;
            switch (mode)
            {
                case MsMode.MSK144: p = PlanMsk(message, txAudioHz, opt, info, out error); break;
                case MsMode.FSK441: p = PlanFsk441(Prepare(message, info), info); break;
                case MsMode.JTMS: p = PlanJtms(Prepare(message, info), info); break;
                case MsMode.ISCAT:
                    char s = char.ToUpperInvariant(iscatSubmode);
                    if (s != 'A' && s != 'B') { error = "sottomodo ISCAT non valido (A o B)"; return null; }
                    p = PlanIscat(Prepare(message, info), s == 'A' ? 1 : 2, info);
                    break;
                case MsMode.JT6M: p = PlanJt6m(Prepare(message, info), info, out error); break;
                default: error = "modo non gestito"; return null;
            }
            if (p == null) { error ??= "messaggio non codificabile"; return null; }
            info.NativeRate = p.Rate;
            info.WaveSamples = p.Total;
            return Fill(p, sampleRate, periodSec, opt);
        }

        // ---- messaggio come lo vede hvmsgen (nbm_ms_txgen): maiuscolo, buffer di 430 spazi
        static char[] Prepare(string message, MsTxInfo info)
        {
            char[] msg = new char[430];
            for (int i = 0; i < msg.Length; i++) msg[i] = ' ';
            bool nonAscii = false;
            for (int i = 0; i < message.Length && i < 420; i++)
            {
                char c = char.ToUpperInvariant(message[i]);
                if (c > 126 || c < 32) { c = ' '; nonAscii = true; }
                msg[i] = c;
            }
            if (nonAscii) AddWarn(info, "caratteri non ASCII trasmessi come spazio");
            return msg;
        }

        static void AddWarn(MsTxInfo info, string w) => info.Warning = info.Warning == null ? w : info.Warning + "; " + w;

        static int LastNonBlank(char[] msg, int from)
        {
            int x;
            for (x = from; x >= 0; x--) if (msg[x] != ' ') break;
            return x;
        }

        static void WarnTruncated(char[] msg, int keep, MsTxInfo info)
        {
            for (int i = keep; i < msg.Length; i++)
                if (msg[i] != ' ') { AddWarn(info, "messaggio tagliato a " + keep + " caratteri"); return; }
        }

        // ---- FSK441 (hvmsgen + abc441)
        static Plan PlanFsk441(char[] msg, MsTxInfo info)
        {
            const int R = 44100, koef = 4, NMSGMAX = 36;
            WarnTruncated(msg, NMSGMAX + 1, info);
            int nmsg = LastNonBlank(msg, NMSGMAX) + 1;
            if (nmsg <= NMSGMAX) nmsg = nmsg + 1;
            int[] itone = new int[3 * nmsg];
            var sent = new StringBuilder();
            var bad = new StringBuilder();
            for (int i = 0; i < nmsg; i++)
            {
                int j = msg[i];
                if (j < 0 || j > 91) j = 32;
                int n = lookup_FSK441_TXRX[j];
                itone[3 * i] = n / 16 + 1;
                itone[3 * i + 1] = (n / 4) % 4 + 1;
                itone[3 * i + 2] = n % 4 + 1;
                char rx = n < c_FSK441_RX.Length ? c_FSK441_RX[n] : '?';
                if (rx != msg[i] && bad.ToString().IndexOf(msg[i]) < 0) bad.Append(msg[i]);
                sent.Append(rx);
            }
            if (bad.Length > 0) AddWarn(info, "caratteri fuori dall'alfabeto FSK441: «" + bad + "»");
            info.SentText = sent.ToString().Trim();
            info.GeneratorText = new string(msg, 0, nmsg).TrimEnd();
            int ndits = 3 * nmsg;
            int nspd = 25 * koef, LTone = 2;
            double df = (double)R / nspd;
            int nrpt = (int)(30.0 * R / (double)(nspd * ndits));
            var p = new Plan { Rate = R, Len = new int[nrpt * ndits], Freq = new double[nrpt * ndits] };
            int k = 0;
            for (int irpt = 0; irpt < nrpt; irpt++)
                for (int m = 0; m < ndits; m++) { p.Len[k] = nspd; p.Freq[k] = (LTone - 1 + itone[m]) * df; k++; }
            p.Total = nrpt * ndits * nspd;
            return p;
        }

        // ---- JTMS (genms, isrch = 0)
        static Plan PlanJtms(char[] msg28, MsTxInfo info)
        {
            const int R = 44100, koef = 4;
            int[] np = { 5, 7, 9, 11, 13, 17, 19, 23, 29, 31, 33, 35, 37 };
            char[] msg = new char[60];
            for (int z = 0; z < 60; z++) msg[z] = ' ';
            for (int z = 0; z < 58; z++) msg[z] = msg28[z];
            WarnTruncated(msg28, 58, info);
            int i = LastNonBlank(msg, 58);
            int iz = i + 2;
            for (i = 0; i < 13; i++) if (np[i] >= iz) break;
            if (i == 13)
            {
                i = 7;   // MSHV: oltre 36 caratteri la lunghezza torna a 23 (il resto non va in aria)
                AddWarn(info, "JTMS: oltre 36 caratteri MSHV trasmette solo i primi 23");
            }
            int msglen = np[i];
            int[] sent = new int[7 * msglen];
            int k = 0;
            var txt = new StringBuilder();
            var bad = new StringBuilder();
            for (int j = 0; j < msglen; j++)
            {
                if (msg[j] == ' ') i = 57;
                else
                {
                    for (i = 0; i < 64; i++) if (msg[j] == cc_JTMS_TX[i]) break;
                    if (i == 64 && bad.ToString().IndexOf(msg[j]) < 0) bad.Append(msg[j]);
                }
                txt.Append(msg[j] == ' ' ? ' ' : cc_JTMS_TX[i & 63]);
                int m = 0;
                for (int n = 5; n >= 0; n--) { sent[k] = 1 & (i >> n); m += sent[k]; k++; }
                sent[k] = m & 1;
                k++;
            }
            if (bad.Length > 0) AddWarn(info, "caratteri fuori dall'alfabeto JTMS (vanno come «0»): «" + bad + "»");
            info.SentText = txt.ToString().Trim();
            info.GeneratorText = new string(msg, 0, msglen).TrimEnd();
            int nsym = k;
            int nsps = 8 * koef;
            double f0 = (double)R / nsps;
            double dfgen = 0.5 * f0;
            double foffset = 1500.0 - f0;
            int NMAX = 30 * R;
            int nrpt = (int)((double)NMAX / (nsym * nsps));
            var p = new Plan { Rate = R, Len = new int[nrpt * nsym], Freq = new double[nrpt * nsym] };
            double f1 = f0 + 0.5 * dfgen + foffset, fz = f0 - 0.5 * dfgen + foffset;
            k = 0;
            for (int irpt = 0; irpt < nrpt; irpt++)
                for (int j = 0; j < nsym; j++) { p.Len[k] = nsps; p.Freq[k] = sent[j] == 1 ? f1 : fz; k++; }
            p.Total = nrpt * nsym * nsps;
            return p;
        }

        // ---- ISCAT (geniscat)
        static Plan PlanIscat(char[] msg, int mode4, MsTxInfo info)
        {
            const int R = 44100, koef = 4;
            WarnTruncated(msg, 37, info);
            int nmsg = LastNonBlank(msg, 36) + 1;
            double nsps = 512.0 * koef / mode4;
            double df = R / nsps;
            double f0 = 47.0 * df;
            if (mode4 == 2) f0 = 13 * df;
            int NMAX = 30 * R;
            int nsym = (int)(NMAX / nsps);
            int nblk = nsync_tx + nlen_tx + ndat_tx;
            int msglen = nmsg + 1;
            int[] imsg = new int[msglen];
            int[] icos = { 0, 1, 3, 2 };
            imsg[0] = 40;
            var txt = new StringBuilder();
            var bad = new StringBuilder();
            for (int i = 0; i < nmsg; i++)
            {
                imsg[i + 1] = 36;
                for (int j = 0; j < 42; j++) if (msg[i] == c_ISCAT_TX[j]) imsg[i + 1] = j;
                if (imsg[i + 1] == 36 && msg[i] != ' ' && bad.ToString().IndexOf(msg[i]) < 0) bad.Append(msg[i]);
                txt.Append(c_ISCAT_TX[imsg[i + 1]]);
            }
            if (bad.Length > 0) AddWarn(info, "caratteri fuori dall'alfabeto ISCAT (vanno come spazio): «" + bad + "»");
            info.SentText = txt.ToString().Trim();
            info.GeneratorText = new string(msg, 0, nmsg);
            int[] itone = new int[nsym];
            int k = 0;
            for (int i = 0; i < nsym; i++)
            {
                int j = i % nblk;
                if (j + 1 <= nsync_tx) itone[i] = icos[j];
                else if (j + 1 > nsync_tx && j + 1 <= nsync_tx + nlen_tx)
                {
                    itone[i] = msglen;
                    if (j + 1 >= nsync_tx + 2)
                    {
                        int n = msglen + 5 * (j + 1 - nsync_tx - 1);
                        if (n > 41) n = n - 42;
                        itone[i] = n;
                    }
                }
                else
                {
                    itone[i] = imsg[k % msglen];
                    k++;
                }
            }
            int ns = (int)Math.Ceiling(nsps);   // il ciclo «i < nsps» con nsps double
            var p = new Plan { Rate = R, Len = new int[nsym], Freq = new double[nsym] };
            for (int m = 0; m < nsym; m++) { p.Len[m] = ns; p.Freq[m] = f0 + itone[m] * df; }
            p.Total = nsym * ns;
            return p;
        }

        // ---- JT6M (gen6m + gentone)
        static Plan PlanJt6m(char[] msg, MsTxInfo info, out string error)
        {
            error = null;
            const int R = 44100, koef = 4;
            int i = LastNonBlank(msg, 58);
            if (LastNonBlank(msg, msg.Length - 1) > 56)
            {
                // gen6m di MSHV scrive fuori da x[178180] oltre 58 caratteri pari: qui si rifiuta
                error = "JT6M: messaggio troppo lungo (massimo 57 caratteri)";
                return null;
            }
            int nmsg = i + 2;
            if (nmsg % 2 == 1) nmsg = nmsg + 1;
            int[] imsg = new int[nmsg];
            var txt = new StringBuilder();
            var bad = new StringBuilder();
            const string pua = "0123456789., /#?$ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            for (int m = 0; m < nmsg; m++)
            {
                char c = msg[m];
                int n = c;
                bool ok = true;
                if (n >= '0' && n <= '9') i = n - '0';
                else if (c == '.') i = 10;
                else if (c == ',') i = 11;
                else if (c == ' ') i = 12;
                else if (c == '/') i = 13;
                else if (c == '#') i = 14;
                else if (c == '?') i = 15;
                else if (c == '$') i = 16;
                else if (n >= 'A' && n <= 'Z') i = n - 'A' + 17;
                else ok = false;   // MSHV: resta il codice del carattere prima (all'inizio l'indice dell'ultimo carattere)
                if (!ok && bad.ToString().IndexOf(c) < 0) bad.Append(c);
                imsg[m] = i;
                txt.Append(i >= 0 && i < pua.Length ? pua[i] : '?');
            }
            if (bad.Length > 0) AddWarn(info, "caratteri fuori dall'alfabeto JT6M (MSHV ripete il codice precedente): «" + bad + "»");
            info.SentText = txt.ToString().Trim();
            info.GeneratorText = new string(msg, 0, nmsg).TrimEnd();
            int nt = 512 * koef;
            int ntones = nmsg / 2 * 3;
            var p = new Plan { Rate = R, Reset = true, Len = new int[ntones], Freq = new double[ntones] };
            int k = 0;
            for (int m = 0; m < nmsg; m += 2)
            {
                foreach (int n in new[] { -1, imsg[m], imsg[m + 1] })
                {
                    p.Len[k] = nt;
                    p.Freq[k] = (double)(n + 51) * R / (512.0 * koef);
                    k++;
                }
            }
            p.Total = ntones * nt;   // nwave = nmsg*512*koef*3/2
            return p;
        }

        // ---- MSK144 / MSK40 (GenMsk::genmsk, mode 0)
        /// <summary>Errore con il testo che uscirebbe: la finestra lo riconosce per tradurlo.</summary>
        public const string NonUguale = "*** bad message *** (sarebbe trasmesso come «{0}»)";

        static Plan PlanMsk(string message, double txAudioHz, MsTxOptions opt, MsTxInfo info, out string error)
        {
            error = null;
            const int R = 48000, koef = 4;
            var sb = new StringBuilder();
            foreach (char ch in message)
            {
                char c = char.ToUpperInvariant(ch);
                sb.Append(c > 126 || c < 32 ? ' ' : c);
            }
            string text = sb.ToString().Trim();
            while (text.Contains("  ")) text = text.Replace("  ", " ");
            if (opt.MskShort) text = ToShort(text, opt);
            info.GeneratorText = text;

            // genmsk: toglie gli spazi in testa e prende 50 caratteri
            char[] buf = new char[430];
            for (int i = 0; i < buf.Length; i++) buf[i] = ' ';
            for (int i = 0; i < text.Length && i < 420; i++) buf[i] = text[i];
            if (text.Length > 50) { error = "*** bad message *** (piu' di 50 caratteri)"; return null; }
            string msg_short = new string(buf, 0, 50);

            int nsym;
            if (text.StartsWith("<") && PackUnpack77.Mid(msg_short, 0, msg_short.IndexOf('>') + 1).Contains(' '))
            {
                // MSK40: stesse condizioni di genmsk40 (se non valgono MSHV non trasmette niente)
                int i1 = msg_short.IndexOf('>');
                string m2 = msg_short;
                while (m2.Contains("  ")) m2 = m2.Replace("  ", " ");
                m2 += " ";
                string crpt = i1 >= 8 ? PackUnpack77.Mid(m2, i1 + 2, 4) : "";
                if (i1 < 8 || Array.IndexOf(MskTables.rpt_msk40, crpt) < 0)
                {
                    error = "*** bad message *** (MSK40: serve «<CALL1 CALL2> rapporto» con -03 +00 +03 +06 +10 +13 +16, R..., RRR, 73)";
                    return null;
                }
                info.Msk40 = true;
                if (Array.IndexOf(MskTables.rpt_msk40, crpt) < 7)
                    AddWarn(info, "MSK40 con rapporto senza R: i decoder (MSHV, WSJT-X) tengono solo R+nn, RRR e 73");
                info.SentText = PackUnpack77.Mid(m2, 0, i1 + 1) + " " + crpt.Trim();
                nsym = 40;
            }
            else
            {
                // controllo come WSJT-X 3.3: il testo deve tornare uguale dall'unpack77 (MSHV lo mostra soltanto)
                var pk = new PackUnpack77();
                bool[] c77 = new bool[120];
                int i3 = -1;
                pk.pack77(msg_short, ref i3, -1, c77);
                string back = pk.unpack77(c77, out bool ok);
                back = (back ?? "").Trim();
                while (back.Contains("  ")) back = back.Replace("  ", " ");
                info.SentText = back;
                if (!ok || back != text)
                {
                    error = string.Format(NonUguale, back);
                    return null;
                }
                nsym = 144;
            }
            int[] i4tone = new int[234];
            new GenMsk().genmsk(buf, i4tone, 0);
            double f0 = 1000.0, df = 1000.0;
            if (opt.MskFollowTxAudio) f0 = txAudioHz - 500.0;
            int nsps = 6 * koef;
            var p = new Plan { Rate = R, Wrap = true, Len = new int[nsym], Freq = new double[nsym] };
            for (int m = 0; m < nsym; m++) { p.Len[m] = nsps; p.Freq[m] = f0 + i4tone[m] * df; }
            p.Total = nsym * nsps;
            return p;
        }

        // macro TX3-TX5 di MSHV con «Sh»: «<HIS MY> R+nn» col rapporto arrotondato ai valori di MSK40 (HvRptLe::format_rpt)
        static string ToShort(string text, MsTxOptions opt)
        {
            string[] w = text.Split(' ');
            if (w.Length != 3 || w[0].StartsWith("<") || w[0] == "CQ") return text;
            if (!string.IsNullOrEmpty(opt.HisCall) && w[0] != opt.HisCall.Trim().ToUpperInvariant()) return text;
            if (!string.IsNullOrEmpty(opt.MyCall) && w[1] != opt.MyCall.Trim().ToUpperInvariant()) return text;
            string t = w[2], r;
            if (t == "RRR" || t == "RR73") r = "RRR";
            else if (t == "73") r = "73";
            else if (t.Length >= 3 && t[0] == 'R' && (t[1] == '+' || t[1] == '-') && int.TryParse(t.Substring(1), out int ir))
                r = "R" + RptMsk40(ir);
            else return text;
            return "<" + w[0] + " " + w[1] + "> " + r;
        }

        static string RptMsk40(int ir)
        {
            if (ir <= -2) return "-03";
            if (ir <= 1) return "+00";
            if (ir <= 4) return "+03";
            if (ir <= 8) return "+06";
            if (ir <= 11) return "+10";
            if (ir <= 14) return "+13";
            return "+16";
        }

        // ---- onda base a Rate, campione per campione come MSHV
        static double[] Native(Plan p)
        {
            double[] y = new double[p.Total];
            double dt = 1.0 / (1.0 * p.Rate);
            int k = 0;
            double pha = 0.0;
            for (int m = 0; m < p.Len.Length; m++)
            {
                double f = p.Freq[m];
                if (p.Reset)
                {
                    for (int i = 0; i < p.Len[m]; i++) y[k++] = Math.Sin(twopi * i * dt * f);
                    continue;
                }
                double dpha = twopi * f * dt;
                for (int i = 0; i < p.Len[m]; i++)
                {
                    pha = pha + dpha;
                    if (p.Wrap && pha > twopi) pha -= twopi;
                    y[k++] = Math.Sin(pha);
                }
            }
            return y;
        }

        // ---- stessa onda calcolata in un istante qualunque (u in campioni a Rate, 0 <= u < Total)
        sealed class Eval
        {
            readonly Plan p;
            readonly int[] start;
            readonly double[] phi0, dpha;
            int cur;
            public readonly double TotalPhase;   // fase a fine onda, modulo 2 pi
            public Eval(Plan p)
            {
                this.p = p;
                int n = p.Len.Length;
                start = new int[n + 1];
                phi0 = new double[n];
                dpha = new double[n];
                double ph = 0;
                for (int m = 0; m < n; m++)
                {
                    start[m + 1] = start[m] + p.Len[m];
                    dpha[m] = twopi * p.Freq[m] / p.Rate;
                    phi0[m] = ph;
                    ph = Math.IEEERemainder(ph + p.Len[m] * dpha[m], twopi);
                }
                TotalPhase = ph;
            }
            public double At(double u) => Math.Sin(Phase(u));
            public double Phase(double u)
            {
                // nel ciclo di MSHV il campione n vale sin(fase dopo n+1 passi): v = u + 1, simbolo con start < v <= fine
                double v = p.Reset ? u : u + 1.0;
                int n = p.Len.Length;
                bool dentro = p.Reset ? (start[cur] <= v && v < start[cur + 1]) : (start[cur] < v && v <= start[cur + 1]);
                if (!dentro)
                {
                    int lo = 0, hi = n - 1;
                    while (lo < hi)
                    {
                        int mid = (lo + hi + 1) >> 1;
                        if (p.Reset ? start[mid] <= v : start[mid] < v) lo = mid; else hi = mid - 1;
                    }
                    cur = lo;
                }
                double x = v - start[cur];
                if (p.Reset) return x * dpha[cur];
                return phi0[cur] + x * dpha[cur];
            }
        }

        // ---- periodo: ritardo, onda ripetuta, silenzio finale, rampa facoltativa
        static float[] Fill(Plan p, int fs, double periodSec, MsTxOptions opt)
        {
            int L = (int)Math.Round(periodSec * fs);
            int d0 = Math.Max(0, (int)Math.Round(opt.StartDelaySec * fs));
            int end = Math.Min(L, L - Math.Max(0, (int)Math.Round(opt.StopBeforeEndSec * fs)));
            float[] y = new float[L];
            if (end <= d0) return y;
            bool cont = opt.MskContinuousPhase && p.Wrap;
            if (fs == p.Rate && opt.ExactNative && !cont)
            {
                double[] w = Native(p);
                for (int j = d0; j < end; j++) y[j] = (float)w[(j - d0) % p.Total];
            }
            else
            {
                var ev = new Eval(p);
                long mod = (long)p.Total * fs;
                for (int j = d0; j < end; j++)
                {
                    long tot = (long)(j - d0) * p.Rate;   // tempo in campioni a Rate * fs, senza deriva
                    long num = tot % mod;
                    double ph = ev.Phase((double)num / fs);
                    if (cont) ph += Math.IEEERemainder((tot / mod) * ev.TotalPhase, twopi);   // trama dopo trama senza salti
                    y[j] = (float)Math.Sin(ph);
                }
            }
            int nr = (int)Math.Round(opt.RampSec * fs);
            nr = Math.Min(nr, (end - d0) / 2);
            for (int i = 0; i < nr; i++)
            {
                float g = (float)(0.5 - 0.5 * Math.Cos(Math.PI * i / nr));
                y[d0 + i] *= g;
                y[end - 1 - i] *= g;
            }
            return y;
        }
    }
}
