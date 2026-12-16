// YA-PING - porting in C# di pack_unpack_msg77.cpp (HvPackUnpackMsg) di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Messaggi a 77 bit di MSK144: unpack77 e pack77 (serve al calcolo dei bit corretti), con la tabella degli hash
// dei nominativi del lato decoder. In MSHV la tabella e' statica; qui e' dell'istanza (un decoder = una tabella).
using System;
using System.Globalization;
using System.Text;

namespace YAPING.Dsp.Msk144
{
    internal sealed class PackUnpack77
    {
        const string c_77_04 = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ/";
        const string c_77_txt = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ+-./?";
        const string a1_28 = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string a2_28 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string a3_28 = "0123456789";
        const string a4_28 = " ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        const int START_POS_MAM = 4, MAM_SLOT_HASH = 12;
        const int MAXHASHD = 600 + START_POS_MAM + MAM_SLOT_HASH;
        readonly int[] ihash10d = new int[MAXHASHD + 12];
        readonly int[] ihash12d = new int[MAXHASHD + 12];
        readonly int[] ihash22d = new int[MAXHASHD + 12];
        readonly string[] callsign_hashd = new string[MAXHASHD + 12];
        int nzhash_pos_writed = START_POS_MAM + MAM_SLOT_HASH;
        const int nzhash_start_writed = START_POS_MAM + MAM_SLOT_HASH;

        public string c1_rx_calls = "", c2_rx_calls = "";

        public PackUnpack77()
        {
            for (int i = 0; i < MAXHASHD + 12; ++i) { ihash10d[i] = -1; ihash12d[i] = -1; ihash22d[i] = -1; callsign_hashd[i] = " "; }
            for (int i = MAXHASHD; i < MAXHASHD + 12; ++i) { ihash10d[i] = 0; ihash12d[i] = 0; ihash22d[i] = 0; callsign_hashd[i] = ""; }
        }

        // ---------------------------------------------------------------- funzioni stile QString
        internal static string Mid(string s, int pos, int n = -1)
        {
            if (s == null) return "";
            int len = s.Length;
            if (pos > len) return "";
            if (pos < 0)
            {
                if (n < 0 || n + pos >= len) return s;
                if (n + pos <= 0) return "";
                n += pos; pos = 0;
            }
            else if ((uint)n > (uint)(len - pos)) n = len - pos;
            return s.Substring(pos, n);
        }
        internal static int IndexOf(string s, string t) => s.IndexOf(t, StringComparison.Ordinal);
        internal static string RightJustified(string s, int w, char f) => s.Length >= w ? s : new string(f, w - s.Length) + s;
        internal static string LeftJustified(string s, int w, char f) => s.Length >= w ? s : s + new string(f, w - s.Length);
        internal static string Trimmed(string s) => s.Trim(' ', '\t', '\n', '\v', '\f', '\r');
        internal static string Remove(string s, char c) => s.Replace(c.ToString(), "");
        static bool IsLetter(char c) => char.IsLetter(c);
        static bool IsDigit(char c) => char.IsDigit(c);
        static string SetAt(string s, int i, char c)
        {
            var b = new StringBuilder(s);
            if (i >= b.Length) b.Append(' ', i + 1 - b.Length);   // QCharRef di Qt5 allunga la stringa
            b[i] = c;
            return b.ToString();
        }
        // QString::toInt (base 10 o 16): spazi ignorati, 0 se fallisce
        internal static int QtToInt(string s, out bool ok, int b = 10)
        {
            string t = Trimmed(s ?? "");
            ok = false;
            if (t.Length == 0) return 0;
            if (b == 10)
            {
                if (long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v) && v >= int.MinValue && v <= int.MaxValue)
                { ok = true; return (int)v; }
                return 0;
            }
            bool neg = false;
            if (t[0] == '+' || t[0] == '-') { neg = t[0] == '-'; t = t.Substring(1); }
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
            if (t.Length == 0) return 0;
            long r = 0;
            foreach (char ch in t)
            {
                int d = ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10 : -1;
                if (d < 0) return 0;
                r = r * 16 + d;
                if (r > int.MaxValue + 1L) return 0;
            }
            if (neg) r = -r;
            if (r < int.MinValue || r > int.MaxValue) return 0;
            ok = true;
            return (int)r;
        }
        internal static int QtToInt(string s) => QtToInt(s, out _);
        static string Pad0(int v, int w) => v.ToString(CultureInfo.InvariantCulture).PadLeft(w, '0');
        static string RemWSpacesInside(string s)
        {
            int n = s.Length;
            for (int i = 0; i < n; i++) s = s.Replace("  ", " ");
            return s;
        }

        // ---------------------------------------------------------------- unpack
        void hash10(int n10, out string c13, string z001, string z002)
        {
            c13 = "<...>";
            if (n10 < 0 || n10 > 1023) return;
            string c001 = Remove(Remove(z001, '<'), '>');
            string c002 = Remove(Remove(z002, '<'), '>');
            for (int i = 0; i < MAXHASHD; ++i)
            {
                if (ihash10d[i] == n10)
                {
                    c13 = callsign_hashd[i];
                    string c003 = Remove(Remove(c13, '<'), '>');
                    if (c001 == c003 || c002 == c003) { c13 = "<...>"; continue; }
                    if (c13[0] != '<') c13 = "<" + c13 + ">";
                    return;
                }
            }
        }
        void hash12(int n12, out string c13, string z001)
        {
            c13 = "<...>";
            if (n12 < 0 || n12 > 4095) return;
            string c001 = Remove(Remove(z001, '<'), '>');
            for (int i = 0; i < MAXHASHD; ++i)
            {
                if (ihash12d[i] == n12)
                {
                    c13 = callsign_hashd[i];
                    string c003 = Remove(Remove(c13, '<'), '>');
                    if (c001 == c003) { c13 = "<...>"; continue; }
                    if (c13[0] != '<') c13 = "<" + c13 + ">";
                    return;
                }
            }
        }
        void hash22(int n22, out string c13)
        {
            c13 = "<...>";
            for (int i = 0; i < MAXHASHD; ++i)
            {
                if (ihash22d[i] == n22)
                {
                    c13 = callsign_hashd[i];
                    if (c13.Length == 0 || c13[0] != '<') c13 = "<" + c13 + ">";
                    return;
                }
            }
        }
        static int BinToInt32(bool[] a, int b_a, int bits_sz)
        {
            int k = 0;
            for (int i = b_a; i < bits_sz; ++i) { k <<= 1; k |= a[i] ? 1 : 0; }
            return k;
        }
        static void mp_short_div(byte[] w, byte[] u, int b_u, int n, int iv, out int ir)
        {
            ir = 0;
            for (int j = 0; j < n; ++j)
            {
                int i = 256 * ir + u[j + b_u];
                w[j] = (byte)(i / iv);
                ir = i % iv;
            }
        }
        static string unpacktext77(bool[] c77)
        {
            string c13 = "";
            byte[] qa = new byte[10], qb = new byte[10];
            int c_77 = 0, c_qa = 1;
            qa[0] = 0;
            for (int i = 0; i < 9; ++i)
            {
                int k = 0, end = i == 0 ? 7 : 8;
                for (int j = 0; j < end; ++j) { k <<= 1; k |= c77[c_77] ? 1 : 0; c_77++; }
                qa[c_qa++] = (byte)k;
            }
            for (int i = 12; i >= 0; --i)
            {
                mp_short_div(qb, qa, 1, 9, 42, out int ir);
                if (ir > -1 && ir < c_77_txt.Length) c13 = c_77_txt[ir] + c13;
                for (int x = 0; x < 9; ++x) qa[x + 1] = qb[x];
            }
            return c13;
        }
        void unpack28(int n28_0, out string c13, out bool success)
        {
            const int MAX22 = 4194304, NTOKENS = 2063592;
            int n, i1, i2, i3, i4, i5, i6;
            success = true;
            c13 = "";
            int n28 = n28_0;
            if (n28 < NTOKENS)
            {
                if (n28 == 0) c13 = "DE";
                if (n28 == 1) c13 = "QRZ";
                if (n28 == 2) c13 = "CQ";
                if (n28 <= 2) goto c900;
                if (n28 <= 1002) { c13 = "CQ_" + Pad0(n28 - 3, 3); goto c900; }
                if (n28 <= 532443)
                {
                    n = n28 - 1003;
                    i1 = n / (27 * 27 * 27); n = n - 27 * 27 * 27 * i1;
                    i2 = n / (27 * 27); n = n - 27 * 27 * i2;
                    i3 = n / 27; i4 = n - 27 * i3;
                    c13 = "" + a4_28[i1] + a4_28[i2] + a4_28[i3] + a4_28[i4];
                    c13 = "CQ_" + Trimmed(c13);
                    goto c900;
                }
            }
            n28 = n28 - NTOKENS;
            if (n28 < MAX22) { hash22(n28, out c13); goto c900; }
            n = n28 - MAX22;
            i1 = n / (36 * 10 * 27 * 27 * 27); n = n - 36 * 10 * 27 * 27 * 27 * i1;
            i2 = n / (10 * 27 * 27 * 27); n = n - 10 * 27 * 27 * 27 * i2;
            i3 = n / (27 * 27 * 27); n = n - 27 * 27 * 27 * i3;
            i4 = n / (27 * 27); n = n - 27 * 27 * i4;
            i5 = n / 27; i6 = n - 27 * i5;
            c13 = "" + a1_28[i1] + a2_28[i2] + a3_28[i3] + a4_28[i4] + a4_28[i5] + a4_28[i6];
            c13 = Trimmed(c13);
        c900:
            c13 = Trimmed(c13);
            if (c13.Contains(' ')) { c13 = "QU1RK"; success = false; }
        }
        static bool to_grid4(int n, ref string grid4)
        {
            int j1 = n / (18 * 10 * 10); if (j1 < 0 || j1 > 17) return false;
            n = n - j1 * 18 * 10 * 10;
            int j2 = n / (10 * 10); if (j2 < 0 || j2 > 17) return false;
            n = n - j2 * 10 * 10;
            int j3 = n / 10; if (j3 < 0 || j3 > 9) return false;
            int j4 = n - j3 * 10; if (j4 < 0 || j4 > 9) return false;
            grid4 = "" + (char)(j1 + 'A') + (char)(j2 + 'A') + (char)(j3 + '0') + (char)(j4 + '0');
            return true;
        }
        static bool to_grid6(int n, ref string grid6)
        {
            int j1 = n / (18 * 10 * 10 * 24 * 24); if (j1 < 0 || j1 > 17) return false;
            n = n - j1 * 18 * 10 * 10 * 24 * 24;
            int j2 = n / (10 * 10 * 24 * 24); if (j2 < 0 || j2 > 17) return false;
            n = n - j2 * 10 * 10 * 24 * 24;
            int j3 = n / (10 * 24 * 24); if (j3 < 0 || j3 > 9) return false;
            n = n - j3 * 10 * 24 * 24;
            int j4 = n / (24 * 24); if (j4 < 0 || j4 > 9) return false;
            n = n - j4 * 24 * 24;
            int j5 = n / 24; if (j5 < 0 || j5 > 23) return false;
            int j6 = n - j5 * 24; if (j6 < 0 || j6 > 23) return false;
            grid6 = "" + (char)(j1 + 'A') + (char)(j2 + 'A') + (char)(j3 + '0') + (char)(j4 + '0') + (char)(j5 + 'A') + (char)(j6 + 'A');
            return true;
        }
        static string Rpt2(int irpt) => irpt > -1 ? "+" + Pad0(irpt, 2) : "-" + Pad0(Math.Abs(irpt), 2);

        public string unpack77(bool[] c77, out bool unpk77_success)
        {
            const int MAXGRID4 = 32400;
            string call_1 = "", call_2 = "", call_3 = "";
            string msg = "";
            bool unpk28_success;
            c1_rx_calls = "";
            c2_rx_calls = "";
            unpk77_success = true;
            int n3 = 4 * (c77[71] ? 1 : 0) + 2 * (c77[72] ? 1 : 0) + (c77[73] ? 1 : 0);
            int i3 = 4 * (c77[74] ? 1 : 0) + 2 * (c77[75] ? 1 : 0) + (c77[76] ? 1 : 0);
            if (i3 == 0 && n3 == 0)
            {
                msg = unpacktext77(c77);
                msg = Trimmed(msg);
                msg = LeftJustified(msg, 18, ' ');
                if (msg[0] == ' ') { unpk77_success = false; return ""; }
            }
            else if (i3 == 0 && n3 == 1)
            {
                int n28a = BinToInt32(c77, 0, 28), n28b = BinToInt32(c77, 28, 56);
                int n10 = BinToInt32(c77, 56, 66), n5 = BinToInt32(c77, 66, 71);
                string crpt = Rpt2(2 * n5 - 30);
                unpack28(n28a, out call_1, out unpk28_success);
                if (!unpk28_success || n28a <= 2) unpk77_success = false;
                unpack28(n28b, out call_2, out unpk28_success);
                if (!unpk28_success || n28b <= 2) unpk77_success = false;
                hash10(n10, out call_3, call_1, call_2);
                if (call_3[0] == '<') msg = call_1 + " RR73; " + call_2 + " " + call_3 + " " + crpt;
                else msg = call_1 + " RR73; " + call_2 + " " + "<" + call_3 + ">" + " " + crpt;
            }
            else if (i3 == 0 && n3 == 2) unpk77_success = false;
            else if (i3 == 0 && (n3 == 3 || n3 == 4))
            {
                // ARRL Field Day: MSK144 lo scarta prima di arrivare qui (msk144decodeframe)
                unpk77_success = false;
            }
            else if (i3 == 0 && n3 == 5)
            {
                int b23 = BinToInt32(c77, 0, 23), b24a = BinToInt32(c77, 23, 47), b24b = BinToInt32(c77, 47, 71);
                msg = (b23.ToString("x") + b24a.ToString("x") + b24b.ToString("x")).ToUpperInvariant();
                msg += "                          ";
                char[] m = msg.ToCharArray();
                for (int i = 0; i < 18; ++i) { if (m[i] != '0') break; m[i] = ' '; }
                msg = Trimmed(new string(m));
            }
            else if (i3 == 0 && n3 == 6) unpk77_success = false;
            else if (i3 == 0 && n3 > 6) unpk77_success = false;
            else if (i3 == 1 || i3 == 2)
            {
                int n28a = BinToInt32(c77, 0, 28), ipa = BinToInt32(c77, 28, 29);
                int n28b = BinToInt32(c77, 29, 57), ipb = BinToInt32(c77, 57, 58);
                int ir = BinToInt32(c77, 58, 59), igrid4 = BinToInt32(c77, 59, 74);
                i3 = BinToInt32(c77, 74, 77);
                unpack28(n28a, out call_1, out unpk28_success);
                if (!unpk28_success) unpk77_success = false;
                unpack28(n28b, out call_2, out unpk28_success);
                if (!unpk28_success) unpk77_success = false;
                bool is_p = false;
                string call_1p = call_1 + "xxx";
                if (Mid(call_1p, 0, 3) == "CQ_") { call_1 = SetAt(call_1, 2, ' '); is_p = true; }
                if (call_1.IndexOf('<') < 0)
                {
                    int i = call_1.Length;
                    if (is_p) i = 2;
                    if (i >= 3 && ipa == 1 && i3 == 1) call_1 += "/R";
                    if (i >= 3 && ipa == 1 && i3 == 2) call_1 += "/P";
                    if (i >= 3)
                    {
                        c1_rx_calls = call_1;
                        save_hash_call(call_1 + "            ", out _, out _, out _);
                    }
                }
                if (call_2.IndexOf('<') < 0)
                {
                    int i = call_2.Length;
                    if (i >= 3 && ipb == 1 && i3 == 1) call_2 += "/R";
                    if (i >= 3 && ipb == 1 && i3 == 2) call_2 += "/P";
                    if (i >= 3)
                    {
                        c2_rx_calls = call_2;
                        save_hash_call(call_2 + "            ", out _, out _, out _);
                    }
                }
                if (igrid4 <= MAXGRID4)
                {
                    string grid4 = "    ";
                    if (!to_grid4(igrid4, ref grid4)) unpk77_success = false;
                    if (ir == 0) msg = call_1 + " " + call_2 + " " + grid4;
                    if (ir == 1) msg = call_1 + " " + call_2 + " R " + grid4;
                    if (Mid(msg, 0, 3) == "CQ " && ir == 1) unpk77_success = false;
                }
                else
                {
                    int irpt = igrid4 - MAXGRID4;
                    if (irpt == 1) msg = call_1 + " " + call_2;
                    if (irpt == 2) msg = call_1 + " " + call_2 + " RRR";
                    if (irpt == 3) msg = call_1 + " " + call_2 + " RR73";
                    if (irpt == 4) msg = call_1 + " " + call_2 + " 73";
                    if (irpt >= 106)
                    {
                        int isnr = (irpt - 101) - 35;
                        if (isnr > 50) isnr = isnr - 101;
                        string crpt = Rpt2(isnr);
                        if (ir == 0) msg = call_1 + " " + call_2 + " " + crpt + " TU";
                        if (ir == 1) msg = call_1 + " " + call_2 + " R" + crpt + " TU";
                    }
                    else if (irpt >= 5)
                    {
                        int isnr = irpt - 35;
                        if (isnr > 50) isnr = isnr - 101;
                        string crpt = Rpt2(isnr);
                        if (ir == 0) msg = call_1 + " " + call_2 + " " + crpt;
                        if (ir == 1) msg = call_1 + " " + call_2 + " R" + crpt;
                    }
                    if (Mid(msg, 0, 3) == "CQ " && irpt >= 2) unpk77_success = false;
                }
            }
            else if (i3 == 3)
            {
                // ARRL RTTY: MSK144 lo scarta prima (msk144decodeframe)
                unpk77_success = false;
            }
            else if (i3 == 4)
            {
                int n120 = BinToInt32(c77, 0, 12);
                long n58 = 0;
                for (int i = 12; i < 70; ++i) { n58 <<= 1; n58 |= c77[i] ? 1L : 0L; }
                int iflip = BinToInt32(c77, 70, 71), nrpt = BinToInt32(c77, 71, 73), icq = BinToInt32(c77, 73, 74);
                char[] c11 = "                ".ToCharArray();
                for (int i = 10; i >= 0; --i)
                {
                    int j = (int)(n58 % 38);
                    c11[i] = c_77_04[j];
                    n58 = n58 / 38;
                }
                string c11s = new string(c11);
                string c110 = Trimmed(c11s);
                hash12(n120, out call_3, c110);
                if (iflip == 0)
                {
                    call_1 = call_3;
                    call_2 = Trimmed(c11s);
                    c2_rx_calls = call_2;
                    save_hash_call(call_2 + "            ", out _, out _, out _);
                }
                else
                {
                    call_1 = Trimmed(c11s);
                    call_2 = call_3;
                    c1_rx_calls = call_1;
                    save_hash_call(call_1 + "            ", out _, out _, out _);
                }
                if (icq == 0)
                {
                    if (nrpt == 0) msg = call_1 + " " + call_2;
                    if (nrpt == 1) msg = call_1 + " " + call_2 + " RRR";
                    if (nrpt == 2) msg = call_1 + " " + call_2 + " RR73";
                    if (nrpt == 3) msg = call_1 + " " + call_2 + " 73";
                }
                else msg = "CQ " + call_2;
            }
            else if (i3 == 5)
            {
                int n12 = BinToInt32(c77, 0, 12), n22 = BinToInt32(c77, 12, 34), ir = BinToInt32(c77, 34, 35);
                int irpt = BinToInt32(c77, 35, 38), iserial = BinToInt32(c77, 38, 49), igrid6 = BinToInt32(c77, 49, 74);
                if (igrid6 < 0 || igrid6 > 18662399) { unpk77_success = false; return ""; }
                hash22(n22, out call_2);
                hash12(n12, out call_1, call_2);
                string cexch = Pad0(52 + irpt, 2) + Pad0(iserial, 4);
                string grid6 = "      ";
                if (!to_grid6(igrid6, ref grid6)) unpk77_success = false;
                msg = call_1 + " " + call_2 + " " + cexch + " " + grid6;
                if (ir == 1) msg = call_1 + " " + call_2 + " R " + cexch + " " + grid6;
            }
            else if (i3 >= 6) unpk77_success = false;

            string msg00 = msg + "xxxx";
            if (Mid(msg00, 0, 4) == "CQ <") unpk77_success = false;
            msg = Trimmed(msg);
            return msg;
        }

        // ---------------------------------------------------------------- hash
        static int ihashcall(string c0, int m)
        {
            const string c = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ/";
            string c1 = c0;
            if (c1.Length > 0 && c1[0] == '<') c1 = Mid(c1, 1, c1.Length - 1) + "             ";
            int i = c1.IndexOf('>');
            if (i > -1)
            {
                char[] a = c1.ToCharArray();
                for (int j = i; j < a.Length; ++j) a[j] = ' ';
                c1 = new string(a);
            }
            ulong n8 = 0;
            unchecked
            {
                for (int j = 0; j < 11; ++j)
                {
                    int z = j < c1.Length ? c.IndexOf(c1[j]) : -1;   // fuori stringa: QChar() di Qt5, non trovato
                    n8 = 38 * n8 + (ulong)(long)z;
                }
                n8 *= 47055833459UL;
            }
            return (int)(n8 >> (64 - m));
        }

        public void save_hash_call_my_his_r1_r2(string call, int pos)
        {
            if (string.IsNullOrEmpty(call)) return;
            string c13 = call + "                    ";
            int n10 = ihashcall(c13, 10), n12 = ihashcall(c13, 12), n22 = ihashcall(c13, 22);
            if (n10 >= 0 && n10 <= 1023) ihash10d[pos] = n10;
            if (n12 >= 0 && n12 <= 4095) ihash12d[pos] = n12;
            ihash22d[pos] = n22;
            int idx = c13.IndexOf(' ');
            callsign_hashd[pos] = Mid(c13, 0, idx);
        }

        void save_hash_call(string c13, out int n10, out int n12, out int n22)
        {
            n10 = n12 = n22 = 0;
            if (c13.Length == 0 || c13[0] == ' ' || Mid(c13, 0, 5) == "<...>") { hashNotSet = true; return; }
            hashNotSet = false;
            n10 = ihashcall(c13, 10);
            n12 = ihashcall(c13, 12);
            n22 = ihashcall(c13, 22);
            for (int i = nzhash_start_writed; i < MAXHASHD; ++i)
                if (ihash22d[i] == n22) return;
            if (n10 >= 0 && n10 <= 1023) ihash10d[nzhash_pos_writed] = n10;
            if (n12 >= 0 && n12 <= 4095) ihash12d[nzhash_pos_writed] = n12;
            ihash22d[nzhash_pos_writed] = n22;
            int idx = c13.IndexOf(' ');
            callsign_hashd[nzhash_pos_writed] = Mid(c13, 0, idx);
            nzhash_pos_writed++;
            if (nzhash_pos_writed > MAXHASHD - 1) nzhash_pos_writed = nzhash_start_writed;
        }
        bool hashNotSet;   // save_hash_call senza calcolo: in MSHV le uscite restano quelle del chiamante
        void save_hash_call_keep(string c13, ref int n10, ref int n12, ref int n22)
        {
            save_hash_call(c13, out int a, out int b, out int d);
            if (!hashNotSet) { n10 = a; n12 = b; n22 = d; }
        }

        // ---------------------------------------------------------------- pack
        static void chkcall(string w, out string bc, out bool cok)
        {
            int i0, nbc, i1, n;
            cok = true;
            bc = Mid(w, 0, 6);
            int n1 = w.IndexOf(' ');
            if (n1 > 11) goto c100;
            if (w.IndexOf('.') >= 0) goto c100;
            if (w.IndexOf('+') >= 0) goto c100;
            if (w.IndexOf('-') >= 0) goto c100;
            if (w.IndexOf('?') >= 0) goto c100;
            if (n1 > 6 && w.IndexOf('/') < 0) goto c100;
            i0 = w.IndexOf('/');
            if (Math.Max(i0, n1 - i0 - 1) > 6) goto c100;
            if (i0 >= 1 && i0 <= n1 - 2)
            {
                if (i0 <= n1 - i0 - 1) bc = Mid(w, i0 + 1, n1 - i0 - 1);
                if (i0 > n1 - i0 - 1) bc = Mid(w, 0, i0);
            }
            bc += "            ";
            nbc = bc.IndexOf(' ');
            if (nbc > 6) goto c100;
            if (!IsLetter(bc[0]) && !IsLetter(bc[1])) goto c100;
            if (Mid(bc, 0, 1) == "Q") goto c100;
            i1 = 0;
            if (IsDigit(bc[1])) i1 = 1;
            if (IsDigit(bc[2])) i1 = 2;
            if (i1 == 0) goto c100;
            if (i1 == nbc - 1) goto c100;
            n = 0;
            for (int i = i1 + 1; i < nbc; ++i)
            {
                int j = bc[i];
                if (j < 'A' || j > 'Z') goto c100;
                n++;
            }
            if (n >= 1 && n <= 3) return;
        c100:
            cok = false;
        }

        static string W13(string s)
        {
            // parola di 13 caratteri come w(i) di MSHV
            char[] a = "             ".ToCharArray();
            for (int j = 0; j < s.Length && j < 13; ++j) a[j] = s[j];
            return new string(a);
        }

        static void split77(ref string msg, out int nwords, string[] w)
        {
            msg = RemWSpacesInside(msg);
            msg = Trimmed(msg);
            msg = msg.ToUpperInvariant();
            string[] ls = msg.Split(' ');
            nwords = ls.Length;
            if (nwords > 20) nwords = 20;
            for (int i = 0; i < nwords; ++i) w[i] = W13(ls[i]);
            if (nwords <= 0) return;
            msg += "                                     ";
            if (nwords < 2) return;
            chkcall(w[2], out _, out bool ok1);
            if (ok1 && Mid(w[0], 0, 3) == "CQ ")
            {
                w[0] = "CQ_" + Mid(w[1], 0, 10);
                for (int i = 0; i < 10; ++i) w[i + 1] = w[i + 2];
                nwords -= 1;
            }
        }

        static void SetArrayBits(long v, int in_bits, bool[] ar, ref int co)
        {
            int izz = in_bits - 1;
            for (int i = 0; i < in_bits; ++i) { ar[co] = (1 & (v >> (izz - i))) != 0; co++; }
        }

        void pack28(string c13, out int n28)
        {
            const int NTOKENS = 2063592, MAX22 = 4194304;
            int n10 = 0, n12 = 0, n22 = 0, iarea, n, i, nplet, npdig, nslet;
            string callsign = "";
            n28 = -1;
            if (Mid(c13, 0, 3) == "DE ") { n28 = 0; goto c900; }
            if (Mid(c13, 0, 4) == "QRZ ") { n28 = 1; goto c900; }
            if (Mid(c13, 0, 3) == "CQ ") { n28 = 2; goto c900; }
            if (Mid(c13, 0, 3) == "CQ_")
            {
                n = c13.IndexOf(' ') - 1;
                if (n >= 3 && n <= 6)
                {
                    int nlet = 0, nnum = 0;
                    for (i = 3; i < n + 1; ++i)
                    {
                        int c = c13[i];
                        if (c >= 'A' && c <= 'Z') nlet++;
                        if (c >= '0' && c <= '9') nnum++;
                    }
                    if (nnum == 3 && nlet == 0)
                    {
                        int nqsy = QtToInt(Mid(c13, 3, nnum));
                        n28 = 3 + nqsy;
                        goto c900;
                    }
                    if (nlet >= 1 && nlet <= 4 && nnum == 0)
                    {
                        string c4 = RightJustified(Mid(c13, 3, n - 3 + 1), 4, ' ');
                        int m = 0;
                        for (i = 0; i < 4; ++i)
                        {
                            int j = 0, c = c4[i];
                            if (c >= 'A' && c <= 'Z') j = c - 'A' + 1;
                            m = 27 * m + j;
                        }
                        n28 = 3 + 1000 + m;
                        goto c900;
                    }
                }
            }
            if (c13.Length > 0 && c13[0] == '<')
            {
                save_hash_call_keep(c13, ref n10, ref n12, ref n22);
                n28 = NTOKENS + n22;
                goto c900;
            }
            n = c13.IndexOf(' ') - 1;
            for (i = n; i >= 1; --i) if (IsDigit(c13[i])) break;
            iarea = i;
            npdig = 0; nplet = 0;
            for (i = 0; i < iarea; ++i)
            {
                if (IsDigit(c13[i])) npdig++;
                if (IsLetter(c13[i])) nplet++;
            }
            nslet = 0;
            for (i = iarea + 1; i < n + 1; ++i) if (IsLetter(c13[i])) nslet++;
            if (iarea < 1 || iarea > 2 || nplet == 0 || npdig >= iarea || nslet > 3)
            {
                save_hash_call_keep(c13, ref n10, ref n12, ref n22);
                n28 = NTOKENS + n22;
                goto c900;
            }
            save_hash_call_keep(c13, ref n10, ref n12, ref n22);
            if (iarea == 1) callsign = " " + Mid(c13, 0, 5) + "      ";
            if (iarea == 2) callsign = Mid(c13, 0, 6) + "      ";
            {
                int i1 = a1_28.IndexOf(callsign[0]), i2 = a2_28.IndexOf(callsign[1]), i3 = a3_28.IndexOf(callsign[2]);
                int i4 = a4_28.IndexOf(callsign[3]), i5 = a4_28.IndexOf(callsign[4]), i6 = a4_28.IndexOf(callsign[5]);
                n28 = 36 * 10 * 27 * 27 * 27 * i1 + 10 * 27 * 27 * 27 * i2 + 27 * 27 * 27 * i3 + 27 * 27 * i4 + 27 * i5 + i6;
                n28 = n28 + NTOKENS + MAX22;
            }
        c900:
            n28 = n28 & ((1 << 28) - 1);
        }

        void pack77_01(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            int n10 = 0, n12 = 0, n22 = 0;
            if (nwords != 5) return;
            if (Trimmed(w[1]) != "RR73;") return;
            if (Mid(w[3], 0, 1) != "<") return;
            if (w[3].IndexOf('>') < 0) return;
            int n = QtToInt(w[4]);
            if (n < -50 || n > 59) return;
            int n5 = (n + 30) / 2;
            if (n5 < 0) n5 = 0;
            if (n5 > 31) n5 = 31;
            chkcall(w[0], out _, out bool ok1);
            if (!ok1) return;
            chkcall(w[2], out _, out bool ok2);
            if (!ok2) return;
            i3 = 0; n3 = 1;
            pack28(w[0], out int n28a);
            pack28(w[2], out int n28b);
            save_hash_call_keep(w[3], ref n10, ref n12, ref n22);
            int co = 0;
            SetArrayBits(n28a, 28, c77, ref co); SetArrayBits(n28b, 28, c77, ref co);
            SetArrayBits(n10, 10, c77, ref co); SetArrayBits(n5, 5, c77, ref co);
            SetArrayBits(n3, 3, c77, ref co); SetArrayBits(i3, 3, c77, ref co);
        }

        static bool is_grid6(string s)
        {
            if (s.Length != 6) return false;
            return s[0] >= 'A' && s[0] <= 'R' && s[1] >= 'A' && s[1] <= 'R' && s[2] >= '0' && s[2] <= '9' &&
                   s[3] >= '0' && s[3] <= '9' && s[4] >= 'A' && s[4] <= 'X' && s[5] >= 'A' && s[5] <= 'X';
        }
        static bool is_grid4(string s)
        {
            if (s.Length != 4) return false;
            return s[0] >= 'A' && s[0] <= 'R' && s[1] >= 'A' && s[1] <= 'R' && s[2] >= '0' && s[2] <= '9' && s[3] >= '0' && s[3] <= '9';
        }

        void pack77_03(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            if (nwords < 4 || nwords > 5) return;
            chkcall(w[0], out _, out bool ok1);
            chkcall(w[1], out _, out bool ok2);
            if (!ok1 || !ok2) return;
            int isec = -1;
            string test = Mid(w[nwords - 1], 0, 3);
            for (int i = 0; i < MskTables.NSEC; ++i) if (MskTables.csec_77[i] == test) { isec = i + 1; break; }
            if (isec == -1) return;
            if (nwords == 5 && Trimmed(w[2]) != "R") return;
            int j = w[nwords - 2].IndexOf(' ') - 1;
            int ntx = QtToInt(Mid(w[nwords - 2], 0, j));
            if (ntx < 1 || ntx > 32) return;
            char crt = j >= 0 ? w[nwords - 2][j] : w[nwords - 2][w[nwords - 2].Length - 1];
            int nclass = crt - 'A';
            int m = w[nwords - 1].IndexOf(' ');
            if (m < 2 || m > 3) return;
            i3 = 0; n3 = 3;
            int intx = ntx - 1;
            if (intx >= 16) { n3 = 4; intx = ntx - 17; }
            pack28(w[0], out int n28a);
            pack28(w[1], out int n28b);
            int ir = 0;
            if (Mid(w[2], 0, 2) == "R ") ir = 1;
            int co = 0;
            SetArrayBits(n28a, 28, c77, ref co); SetArrayBits(n28b, 28, c77, ref co);
            SetArrayBits(ir, 1, c77, ref co); SetArrayBits(intx, 4, c77, ref co);
            SetArrayBits(nclass, 3, c77, ref co); SetArrayBits(isec, 7, c77, ref co);
            SetArrayBits(n3, 3, c77, ref co); SetArrayBits(i3, 3, c77, ref co);
        }

        void pack77_1(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            const int MAXGRID4 = 32400;
            string c1, c2, c3, c13, grid4;
            int c3_c, ir = 0, irpt = 0, ipa, ipb, igrid4;
            if (nwords < 2 || nwords > 4) return;
            chkcall(w[0], out string bcall_1, out bool ok1);
            chkcall(w[1], out string bcall_2, out bool ok2);
            if (Mid(w[0], 0, 3) == "DE " || Mid(w[0], 0, 3) == "CQ_" || Mid(w[0], 0, 3) == "CQ " || Mid(w[0], 0, 3) == "QRZ ") ok1 = true;
            if (Mid(w[0], 0, 1) == "<" && w[0].IndexOf('>') >= 5) ok1 = true;
            if (Mid(w[1], 0, 1) == "<" && w[1].IndexOf('>') >= 5) ok2 = true;
            if (!ok1 || !ok2) return;
            if (Mid(w[0], 0, 1) == "<" && w[1].IndexOf('/') > -1) return;
            if (Mid(w[1], 0, 1) == "<" && w[0].IndexOf('/') > -1) return;
            if (nwords == 2 && (!ok2 || w[1].IndexOf('/') >= 1)) return;
            if (nwords == 2) goto c10;

            if (nwords == 4 && Mid(w[3], 0, 3) == "TU ")
            {
                c1 = Mid(w[nwords - 2], 0, 1);
                c2 = Mid(w[nwords - 2], 0, 2);
                c3_c = w[nwords - 2].IndexOf(' ');
                c3 = Mid(w[nwords - 2], 0, c3_c);
                if (c1 == "+" || c1 == "-")
                {
                    ir = 0;
                    irpt = QtToInt(c3, out bool okk);
                    if (!okk) return;
                    if (irpt >= -50 && irpt <= -31) irpt = irpt + 101;
                    irpt = irpt + 35 + 101;
                    goto c10;
                }
                else if (c2 == "R+" || c2 == "R-")
                {
                    ir = 1;
                    irpt = QtToInt(Mid(c3, 1, c3_c - 1), out bool okk);
                    if (!okk) return;
                    if (irpt >= -50 && irpt <= -31) irpt = irpt + 101;
                    irpt = irpt + 35 + 101;
                    goto c10;
                }
            }

            c1 = Mid(w[nwords - 1], 0, 1);
            c2 = Mid(w[nwords - 1], 0, 2);
            c3_c = w[nwords - 1].IndexOf(' ');
            c3 = Mid(w[nwords - 1], 0, c3_c);
            if (!is_grid4(Mid(w[nwords - 1], 0, 4)) && c1 != "+" && c1 != "-" && c2 != "R+" && c2 != "R-" &&
                c3 != "RRR" && c3 != "RR73" && c3 != "73") return;
            if (c1 == "+" || c1 == "-")
            {
                ir = 0;
                irpt = QtToInt(c3, out bool okk);
                if (!okk) return;
                if (irpt >= -50 && irpt <= -31) irpt = irpt + 101;
                irpt += 35;
            }
            else if (c2 == "R+" || c2 == "R-")
            {
                ir = 1;
                irpt = QtToInt(Mid(c3, 1, c3_c - 1), out bool okk);
                if (!okk) return;
                if (irpt >= -50 && irpt <= -31) irpt = irpt + 101;
                irpt = irpt + 35;
            }
            else if (c3 == "RRR") { ir = 0; irpt = 2; }
            else if (c3 == "RR73") { ir = 0; irpt = 3; }
            else if (c3 == "73") { ir = 0; irpt = 4; }
        c10:
            int i1psuffix = IndexOf(w[0], "/P ");
            int i2psuffix = IndexOf(w[1], "/P ");
            if (nwords == 2 || nwords == 3 || (nwords == 4 && (Mid(w[2], 0, 2) == "R " || Mid(w[3], 0, 3) == "TU ")))
            {
                n3 = 0;
                i3 = 1;
                if (i1psuffix >= 3 || i2psuffix >= 3) i3 = 2;
            }
            c13 = bcall_1 + "            ";
            if (Mid(c13, 0, 3) == "CQ_" || Mid(w[0], 0, 1) == "<") c13 = w[0];
            pack28(c13, out int n28a);
            c13 = bcall_2 + "            ";
            if (Mid(w[1], 0, 1) == "<") c13 = w[1];
            pack28(c13, out int n28b);
            ipa = 0; ipb = 0;
            if (i1psuffix >= 3 || IndexOf(w[0], "/R ") >= 3) ipa = 1;
            if (i2psuffix >= 3 || IndexOf(w[1], "/R ") >= 3) ipb = 1;
            grid4 = Mid(w[nwords - 1], 0, 4);
            if (is_grid4(grid4))
            {
                ir = 0;
                if (Mid(w[2], 0, 2) == "R ") ir = 1;
                igrid4 = (grid4[0] - 'A') * 18 * 10 * 10 + (grid4[1] - 'A') * 10 * 10 + (grid4[2] - '0') * 10 + (grid4[3] - '0');
            }
            else igrid4 = MAXGRID4 + irpt;
            if (nwords == 2) { ir = 0; irpt = 1; igrid4 = MAXGRID4 + irpt; }
            int co = 0;
            SetArrayBits(n28a, 28, c77, ref co); SetArrayBits(ipa, 1, c77, ref co);
            SetArrayBits(n28b, 28, c77, ref co); SetArrayBits(ipb, 1, c77, ref co);
            SetArrayBits(ir, 1, c77, ref co); SetArrayBits(igrid4, 15, c77, ref co);
            SetArrayBits(i3, 3, c77, ref co);
        }

        void pack77_3(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            if (Mid(w[0], 0, 1) == "<" && Mid(w[1], 0, 1) == "<") return;
            if (nwords == 4 || nwords == 5 || nwords == 6)
            {
                int i1 = 0;
                if (Trimmed(w[0]) == "TU;") i1 = 1;
                chkcall(w[i1], out _, out bool ok1);
                chkcall(w[i1 + 1], out _, out bool ok2);
                if (!ok1 || !ok2) return;
                string crpt = Mid(w[nwords - 2], 0, 3);
                int nserial = -1;
                if (Mid(crpt, 0, 1) == "5" && string.CompareOrdinal(Mid(crpt, 1, 1), "2") >= 0 && string.CompareOrdinal(Mid(crpt, 1, 1), "9") <= 0 && Mid(crpt, 2, 1) == "9")
                    nserial = QtToInt(w[nwords - 1]);
                string mult = "   ";
                int imult = -1;
                for (int i = 0; i < MskTables.NUSCAN; ++i)
                    if (MskTables.cmult_77[i] == Mid(w[nwords - 1], 0, 3)) { imult = i + 1; mult = MskTables.cmult_77[i]; break; }
                int nexch = 0;
                if (nserial > 0) nexch = nserial;
                if (imult > 0) nexch = 8000 + imult;
                if (mult != "   " || nserial > 0)
                {
                    i3 = 3; n3 = 0;
                    int itu = 0;
                    if (Trimmed(w[0]) == "TU;") itu = 1;
                    pack28(w[0 + itu], out int n28a);
                    pack28(w[1 + itu], out int n28b);
                    int ir = 0;
                    if (Mid(w[2 + itu], 0, 2) == "R ") ir = 1;
                    int irpt = QtToInt(w[2 + itu + ir]);
                    irpt = (irpt - 509) / 10 - 2;
                    if (irpt < 0) irpt = 0;
                    if (irpt > 7) irpt = 7;
                    int co = 0;
                    SetArrayBits(itu, 1, c77, ref co); SetArrayBits(n28a, 28, c77, ref co);
                    SetArrayBits(n28b, 28, c77, ref co); SetArrayBits(ir, 1, c77, ref co);
                    SetArrayBits(irpt, 3, c77, ref co); SetArrayBits(nexch, 13, c77, ref co);
                    SetArrayBits(i3, 3, c77, ref co);
                }
            }
        }

        void pack77_4(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            i3 = -1;
            if (nwords == 2 || nwords == 3)
            {
                int iflip = 0;
                string call_1 = w[0];
                int c1_c = call_1.IndexOf(' ');
                if (Mid(call_1, 0, 1) == "<") call_1 = Mid(w[0], 1, c1_c - 2) + "            ";
                string call_2 = w[1];
                int c2_c = call_2.IndexOf(' ');
                if (Mid(call_2, 0, 1) == "<") call_2 = Mid(w[1], 1, c2_c - 2) + "            ";
                chkcall(call_1, out string bcall_1, out bool ok1);
                chkcall(call_2, out string bcall_2, out bool ok2);
                if (Trimmed(call_1) == Trimmed(bcall_1) && Trimmed(call_2) == Trimmed(bcall_2) && ok1 && ok2) return;
                int icq = 0;
                if (Trimmed(w[0]) == "CQ" || (ok1 && ok2))
                {
                    if (Trimmed(w[0]) == "CQ" && w[1].IndexOf(' ') <= 4) return;
                    i3 = 4; n3 = 0;
                    if (Trimmed(w[0]) == "CQ") icq = 1;
                }
                int n10 = 0, n12 = 0, n22 = 0;
                string c11 = "";
                if (icq == 1)
                {
                    iflip = 0; n12 = 0;
                    c11 = RightJustified(Mid(call_2, 0, 11), 11, ' ');
                    save_hash_call_keep(w[1], ref n10, ref n12, ref n22);
                }
                else if (Mid(w[0], 0, 1) == "<")
                {
                    iflip = 0; i3 = 4;
                    save_hash_call_keep(w[0], ref n10, ref n12, ref n22);
                    c11 = RightJustified(Mid(call_2, 0, 11), 11, ' ');
                }
                else if (Mid(w[1], 0, 1) == "<")
                {
                    iflip = 1; i3 = 4;
                    save_hash_call_keep(w[1], ref n10, ref n12, ref n22);
                    c11 = RightJustified(Mid(call_1, 0, 11), 11, ' ');
                }
                long n58 = 0;
                for (int i = 0; i < 11; ++i)
                {
                    int nn = i < c11.Length ? c_77_04.IndexOf(c11[i]) : 0;
                    if (nn < 0) nn = 0;
                    n58 = n58 * 38 + nn;
                }
                int nrpt = 0;
                if (Trimmed(w[2]) == "RRR") nrpt = 1;
                if (Trimmed(w[2]) == "RR73") nrpt = 2;
                if (Trimmed(w[2]) == "73") nrpt = 3;
                if (icq == 1) { iflip = 0; nrpt = 0; }
                int co = 0;
                SetArrayBits(n12, 12, c77, ref co);
                SetArrayBits(n58, 58, c77, ref co);
                SetArrayBits(iflip, 1, c77, ref co); SetArrayBits(nrpt, 2, c77, ref co);
                SetArrayBits(icq, 1, c77, ref co); SetArrayBits(i3, 3, c77, ref co);
            }
        }

        void pack77_5(int nwords, string[] w, ref int i3, ref int n3, bool[] c77)
        {
            if (nwords < 4 || nwords > 5) return;
            if (Mid(w[0], 0, 1) != "<" || Mid(w[1], 0, 1) != "<") return;
            int nx = QtToInt(w[nwords - 2]);
            if (nx < 520001 || nx > 594095) return;
            if (!is_grid6(Mid(w[nwords - 1], 0, 6))) return;
            i3 = 5; n3 = 0;
            int n10 = 0, n10a = 0, n12 = 0, n12a = 0, n22 = 0;
            save_hash_call_keep(w[0], ref n10, ref n12, ref n22);
            int i2 = w[0].IndexOf('>');
            string c13 = Mid(w[0], 1, i2 - 1) + "             ";
            n12 = ihashcall(c13, 12);
            save_hash_call_keep(w[1], ref n10a, ref n12a, ref n22);
            i2 = w[1].IndexOf('>');
            c13 = Mid(w[1], 1, i2 - 1) + "             ";
            n22 = ihashcall(c13, 22);
            int ir = 0;
            if (Mid(w[2], 0, 2) == "R ") ir = 1;
            int irpt = nx / 10000 - 52;
            int iserial = nx % 10000;
            if (iserial > 2047) iserial = 2047;
            string grid6 = Mid(w[nwords - 1], 0, 6);
            int igrid6 = (grid6[0] - 'A') * 18 * 10 * 10 * 24 * 24 + (grid6[1] - 'A') * 10 * 10 * 24 * 24 + (grid6[2] - '0') * 10 * 24 * 24 +
                         (grid6[3] - '0') * 24 * 24 + (grid6[4] - 'A') * 24 + (grid6[5] - 'A');
            int co = 0;
            SetArrayBits(n12, 12, c77, ref co); SetArrayBits(n22, 22, c77, ref co);
            SetArrayBits(ir, 1, c77, ref co); SetArrayBits(irpt, 3, c77, ref co);
            SetArrayBits(iserial, 11, c77, ref co); SetArrayBits(igrid6, 25, c77, ref co);
            SetArrayBits(i3, 3, c77, ref co);
        }

        static void int_to_8bit(int v, byte[] creg)
        {
            for (int i = 0; i < 4; ++i) creg[i] = (byte)((v >> (i * 8)) & 255);
        }
        static void mp_short_add(byte[] w, byte[] u, int beg_u, int n, int iv)
        {
            byte[] creg = new byte[4];
            int ireg = 256 * iv;
            int_to_8bit(ireg, creg);
            for (int j = n - 1; j >= 0; --j)
            {
                ireg = u[j + beg_u] + creg[1];
                int_to_8bit(ireg, creg);
                w[j + 1] = creg[0];
            }
            w[0] = creg[1];
        }
        static void mp_short_mult(byte[] w, byte[] u, int beg_u, int n, int iv)
        {
            byte[] creg = new byte[4];
            int ireg = 0;
            int_to_8bit(ireg, creg);
            for (int j = n - 1; j >= 0; --j)
            {
                ireg = u[j + beg_u] * iv + creg[1];
                int_to_8bit(ireg, creg);
                w[j + 1] = creg[0];
            }
            w[0] = creg[1];
        }
        static void packtext77(string c13, ref int i3, ref int n3, bool[] c71)
        {
            byte[] qa = new byte[10], qb = new byte[10];
            i3 = 0; n3 = 0;
            string w = RightJustified(c13, 13, ' ');
            for (int i = 0; i < 13; ++i)
            {
                int j = c_77_txt.IndexOf(w[i]);
                if (j < 0) j = 0;
                mp_short_mult(qb, qa, 1, 9, 42);
                mp_short_add(qa, qb, 1, 9, j);
            }
            int co = 0;
            SetArrayBits(qa[1], 7, c71, ref co);
            for (int k = 2; k <= 9; k++) SetArrayBits(qa[k], 8, c71, ref co);
            SetArrayBits(n3, 3, c71, ref co);
            SetArrayBits(i3, 3, c71, ref co);
        }

        public void pack77(string msg, ref int i3, int n3_in, bool[] c77)
        {
            int n3 = n3_in;
            int nwords = 0;
            string[] w = new string[19 + 5];
            msg += " ";
            for (int i = 0; i < w.Length; ++i) w[i] = "             ";
            if (i3 == 0 && n3 == 5) goto c5;
            split77(ref msg, out nwords, w);
            i3 = -1; n3 = -1;
            if (Mid(msg, 0, 3) == "CQ " || Mid(msg, 0, 3) == "DE " || Mid(msg, 0, 4) == "QRZ ") goto c100;
            pack77_01(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0 || n3 >= 1) return;
            pack77_03(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0) return;
            if (nwords >= 2) goto c100;
        c5:
            {
                int i0 = msg.IndexOf(' ');
                string c18 = RightJustified(Mid(msg, 0, i0), 18, '0');
                int[] ntel = new int[3];
                bool ok;
                ntel[0] = QtToInt(Mid(c18, 0, 6), out ok, 16); if (!ok) ntel[0] = -1;
                ntel[1] = QtToInt(Mid(c18, 6, 6), out ok, 16); if (!ok) ntel[1] = -1;
                ntel[2] = QtToInt(Mid(c18, 12, 6), out ok, 16); if (!ok) ntel[2] = -1;
                if (ntel[0] >= (1 << 23)) goto c800;
                if (ntel[0] >= 0 && ntel[1] >= 0 && ntel[2] >= 0)
                {
                    i3 = 0; n3 = 5;
                    int co = 0;
                    SetArrayBits(ntel[0], 23, c77, ref co); SetArrayBits(ntel[1], 24, c77, ref co);
                    SetArrayBits(ntel[2], 24, c77, ref co); SetArrayBits(n3, 3, c77, ref co);
                    SetArrayBits(i3, 3, c77, ref co);
                    return;
                }
            }
        c100:
            pack77_1(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0) return;
            pack77_3(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0) return;
            pack77_4(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0) return;
            pack77_5(nwords, w, ref i3, ref n3, c77);
            if (i3 >= 0) return;
        c800:
            msg = Mid(msg, 0, 13);
            packtext77(msg, ref i3, ref n3, c77);
        }
    }
}
