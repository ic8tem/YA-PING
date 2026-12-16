// YA-PING - porting in C# di genmesage_msk.cpp (GenMsk) e nhash.cpp di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Solo la parte che serve al decoder: i toni di un messaggio (per contare i bit corretti), hash di MSK40.
using System;

namespace YAPING.Dsp.Msk144
{
    internal sealed class GenMsk
    {
        public readonly PackUnpack77 TPackUnpackMsg77 = new PackUnpack77();

        // ---- nhash (lookup3 hashlittle di Bob Jenkins, dominio pubblico)
        static uint Rot(uint x, int k) => (x << k) | (x >> (32 - k));
        public static uint nhash(byte[] key, int length, uint initval)
        {
            uint a, b, c;
            a = b = c = 0xdeadbeef + (uint)length + initval;
            int p = 0;
            unchecked
            {
                while (length > 12)
                {
                    a += key[p] + ((uint)key[p + 1] << 8) + ((uint)key[p + 2] << 16) + ((uint)key[p + 3] << 24);
                    b += key[p + 4] + ((uint)key[p + 5] << 8) + ((uint)key[p + 6] << 16) + ((uint)key[p + 7] << 24);
                    c += key[p + 8] + ((uint)key[p + 9] << 8) + ((uint)key[p + 10] << 16) + ((uint)key[p + 11] << 24);
                    a -= c; a ^= Rot(c, 4); c += b;
                    b -= a; b ^= Rot(a, 6); a += c;
                    c -= b; c ^= Rot(b, 8); b += a;
                    a -= c; a ^= Rot(c, 16); c += b;
                    b -= a; b ^= Rot(a, 19); a += c;
                    c -= b; c ^= Rot(b, 4); b += a;
                    length -= 12;
                    p += 12;
                }
                switch (length)
                {
                    case 12: c += (uint)key[p + 11] << 24; goto case 11;
                    case 11: c += (uint)key[p + 10] << 16; goto case 10;
                    case 10: c += (uint)key[p + 9] << 8; goto case 9;
                    case 9: c += key[p + 8]; goto case 8;
                    case 8: b += (uint)key[p + 7] << 24; goto case 7;
                    case 7: b += (uint)key[p + 6] << 16; goto case 6;
                    case 6: b += (uint)key[p + 5] << 8; goto case 5;
                    case 5: b += key[p + 4]; goto case 4;
                    case 4: a += (uint)key[p + 3] << 24; goto case 3;
                    case 3: a += (uint)key[p + 2] << 16; goto case 2;
                    case 2: a += (uint)key[p + 1] << 8; goto case 1;
                    case 1: a += key[p]; break;
                    case 0: return c;
                }
                c ^= b; c -= Rot(b, 14);
                a ^= c; a -= Rot(c, 11);
                b ^= a; b -= Rot(a, 25);
                c ^= b; c -= Rot(b, 16);
                a ^= c; a -= Rot(c, 4);
                b ^= a; b -= Rot(a, 14);
                c ^= b; c -= Rot(b, 24);
            }
            return c;
        }

        static int hash(string s, int len)
        {
            byte[] word = new byte[50];
            for (int i = 0; i < 50; i++) word[i] = (byte)' ';
            for (int i = 0; i < s.Length && i < 50; i++) word[i] = (byte)s[i];
            uint i2 = nhash(word, len, 146);
            i2 = 32767 & i2;
            return (int)(i2 & 32767);
        }

        /// <summary>Hash a 12 bit dei due nominativi di un messaggio breve MSK40.</summary>
        public static int hash_msk40(string s) => hash(s, 37) & 4095;

        static string RemWSpacesInside(string s)
        {
            int n = s.Length;
            for (int i = 0; i < n; i++) s = s.Replace("  ", " ");
            return s;
        }

        // ---- MSK40: toni di "<CALL1 CALL2> rpt"
        static void genmsk40(string msg, int[] itone)
        {
            for (int i = 0; i < 234; i++) itone[i] = 0;
            int i1 = msg.IndexOf('>');
            if (i1 < 8) return;
            msg = RemWSpacesInside(msg);
            msg += " ";
            string crpt = PackUnpack77.Mid(msg, i1 + 2, 4);
            int irpt;
            for (irpt = 0; irpt < 16; irpt++) if (crpt == MskTables.rpt_msk40[irpt]) break;
            if (irpt >= 16) return;
            string hashmsg = PackUnpack77.Mid(msg, 1, i1 - 1);
            int ihash = hash_msk40(hashmsg);
            int ig = 16 * ihash + irpt;
            byte[] message = new byte[16], codeword = new byte[32];
            for (int i = 0; i < 16; i++) message[i] = (byte)(1 & (ig >> i));
            MskLdpc.encode_msk40(message, codeword);
            int[] bitseq = new int[41];   // l'ultimo (fuori dall'array in MSHV) non entra nei toni usati
            for (int i = 0; i < 8; i++) bitseq[i] = MskTables.s8r[i];
            for (int i = 0; i < 32; i++) bitseq[8 + i] = codeword[i];
            for (int i = 0; i < 40; i++) bitseq[i] = 2 * bitseq[i] - 1;
            for (int i = 0; i < 20; i++)
            {
                itone[2 * i] = (bitseq[2 * i + 1] * bitseq[2 * i] + 1) / 2;
                itone[2 * i + 1] = -(bitseq[2 * i + 1] * bitseq[(2 * i + 1) % 40 + 1] - 1) / 2;
            }
            for (int i = 0; i < 40; i++) itone[i] = -itone[i] + 1;
        }

        // ---- MSK144 v2: toni di un messaggio a 77 bit
        static void genmsk144(int[] i4tone, bool[] c77)
        {
            bool[] codeword = new bool[130];
            int[] bitseq = new int[145];
            MskLdpc.encode_128_90(c77, codeword);
            for (int i = 0; i < 8; i++) bitseq[i] = MskTables.s8[i];
            for (int i = 8; i < 56; i++) bitseq[i] = codeword[i - 8] ? 1 : 0;
            for (int i = 56; i < 64; i++) bitseq[i] = MskTables.s8[i - 56];
            for (int i = 64; i < 144; i++) bitseq[i] = codeword[48 + i - 64] ? 1 : 0;
            for (int i = 0; i < 144; i++) bitseq[i] = 2 * bitseq[i] - 1;
            for (int i = 0; i < 72; i++)
            {
                i4tone[2 * i] = (bitseq[2 * i + 1] * bitseq[2 * i] + 1) / 2;
                i4tone[2 * i + 1] = -(bitseq[2 * i + 1] * bitseq[(2 * i + 1) % 144 + 1] - 1) / 2;
            }
            for (int i = 0; i < 144; i++) i4tone[i] = -i4tone[i] + 1;
        }

        /// <summary>genmsk di MSHV con f_generate=false: solo i toni (i4tone, 234 posti). mode = modo MSHV (0 = MSK144).</summary>
        public void genmsk(char[] message, int[] i4tone, int mode)
        {
            int x;
            bool[] c77 = new bool[120];
            for (x = 0; x < 50; x++) if (message[x] != ' ') break;
            int c = 0;
            var sb = new System.Text.StringBuilder();
            for (int i = x; i < 50; i++) { message[c] = message[i]; sb.Append(message[i]); c++; }
            string msg_short = sb.ToString();
            for (int i = 0; i < 234; i++) i4tone[i] = 0;
            if (message[0] == '<')
            {
                int next_ = msg_short.IndexOf('>');
                if (PackUnpack77.Mid(msg_short, 0, next_ + 1).Contains(' '))
                {
                    if (mode == 0)
                    {
                        genmsk40(msg_short, i4tone);
                        i4tone[40] = -40;
                    }
                    return;
                }
            }
            int i3 = -1;
            TPackUnpackMsg77.pack77(msg_short, ref i3, -1, c77);
            if (mode == 0 || mode == 12) genmsk144(i4tone, c77);
        }
    }
}
