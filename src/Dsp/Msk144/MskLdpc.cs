// YA-PING - porting in C# di genmesage_msk.cpp, bpdecode_msk.h e bpdecode_msk_128_90.h di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Codici LDPC di MSK144 (128,90) e MSK40 (32,16), CRC13 e codificatori. Tabelle immutabili: nessuno stato condiviso.
using System;

namespace YAPING.Dsp.Msk144
{
    internal static class MskLdpc
    {
        // ---- MSK144 v2: (128,90), N=128 K=90 M=38
        static readonly int[,] Mn_msk144_128_90_ =
            {{21,34,36},
            {1,8,28},
            {2,9,37},
            {3,7,19},
            {4,16,32},
            {2,5,22},
            {6,13,25},
            {10,31,33},
            {11,24,27},
            {12,15,23},
            {14,18,26},
            {17,20,29},
            {17,30,34},
            {6,34,35},
            {1,10,30},
            {3,18,23},
            {4,12,25},
            {5,28,36},
            {7,14,21},
            {8,15,31},
            {9,27,32},
            {11,19,35},
            {13,16,37},
            {20,24,38},
            {21,22,26},
            {12,29,33},
            {1,17,35},
            {2,28,30},
            {3,10,32},
            {4,8,36},
            {5,19,29},
            {6,20,27},
            {7,22,37},
            {9,11,33},
            {13,24,26},
            {14,31,34},
            {15,16,25},
            {13,18,38},
            {8,20,23},
            {1,32,33},
            {2,17,19},
            {3,24,34},
            {4,7,38},
            {5,11,31},
            {6,18,21},
            {9,15,36},
            {10,16,28},
            {12,26,30},
            {14,27,29},
            {22,25,35},
            {23,30,32},
            {4,11,37},
            {1,14,23},
            {2,8,25},
            {3,13,27},
            {5,10,37},
            {6,16,31},
            {7,15,18},
            {9,22,24},
            {12,19,36},
            {17,26,38},
            {20,21,33},
            {20,28,35},
            {4,29,34},
            {1,26,36},
            {2,23,34},
            {3,9,38},
            {5,6,17},
            {7,27,35},
            {8,14,32},
            {10,15,22},
            {11,18,29},
            {12,13,28},
            {16,19,33},
            {21,25,31},
            {24,30,37},
            {1,3,21},
            {2,18,31},
            {4,6,9},
            {5,8,33},
            {7,29,32},
            {10,13,19},
            {11,22,23},
            {12,27,34},
            {14,15,30},
            {16,27,38},
            {17,28,37},
            {20,25,26},
            {5,24,35},
            {3,6,36},
            {1,12,31},
            {2,4,33},
            {3,16,30},
            {1,2,24},
            {5,23,27},
            {6,28,32},
            {7,17,36},
            {8,22,38},
            {9,18,20},
            {10,21,29},
            {11,13,34},
            {4,14,20},
            {11,30,38},
            {14,35,37},
            {15,19,26},
            {3,28,29},
            {7,8,9},
            {5,18,34},
            {13,15,17},
            {12,16,35},
            {10,23,25},
            {19,21,37},
            {17,27,31},
            {24,25,36},
            {1,18,19},
            {6,26,33},
            {22,31,32},
            {3,20,22},
            {4,21,27},
            {2,13,29},
            {6,7,12},
            {15,24,32},
            {9,25,30},
            {23,37,38},
            {5,16,26},
            {11,14,28},
            {33,36,38},
            {8,10,35}};
        static readonly int[,] Nm_msk144_128_90_ =
            {{2,15,27,40,53,65,77,91,94,115,0},
            {3,6,28,41,54,66,78,92,94,120,0},
            {4,16,29,42,55,67,77,90,93,106,118},
            {5,17,30,43,52,64,79,92,102,119,0},
            {6,18,31,44,56,68,80,89,95,108,125},
            {7,14,32,45,57,68,79,90,96,116,121},
            {4,19,33,43,58,69,81,97,107,121,0},
            {2,20,30,39,54,70,80,98,107,128,0},
            {3,21,34,46,59,67,79,99,107,123,0},
            {8,15,29,47,56,71,82,100,111,128,0},
            {9,22,34,44,52,72,83,101,103,126,0},
            {10,17,26,48,60,73,84,91,110,121,0},
            {7,23,35,38,55,73,82,101,109,120,0},
            {11,19,36,49,53,70,85,102,104,126,0},
            {10,20,37,46,58,71,85,105,109,122,0},
            {5,23,37,47,57,74,86,93,110,125,0},
            {12,13,27,41,61,68,87,97,109,113,0},
            {11,16,38,45,58,72,78,99,108,115,0},
            {4,22,31,41,60,74,82,105,112,115,0},
            {12,24,32,39,62,63,88,99,102,118,0},
            {1,19,25,45,62,75,77,100,112,119,0},
            {6,25,33,50,59,71,83,98,117,118,0},
            {10,16,39,51,53,66,83,95,111,124,0},
            {9,24,35,42,59,76,89,94,114,122,0},
            {7,17,37,50,54,75,88,111,114,123,0},
            {11,25,35,48,61,65,88,105,116,125,0},
            {9,21,32,49,55,69,84,86,95,113,119},
            {2,18,28,47,63,73,87,96,106,126,0},
            {12,26,31,49,64,72,81,100,106,120,0},
            {13,15,28,48,51,76,85,93,103,123,0},
            {8,20,36,44,57,75,78,91,113,117,0},
            {5,21,29,40,51,70,81,96,117,122,0},
            {8,26,34,40,62,74,80,92,116,127,0},
            {1,13,14,36,42,64,66,84,101,108,0},
            {14,22,27,50,63,69,89,104,110,128,0},
            {1,18,30,46,60,65,90,97,114,127,0},
            {3,23,33,52,56,76,87,104,112,124,0},
            {24,38,43,61,67,86,98,103,124,127,0}};
        static readonly int[] nrw_msk144_128_90 = {10,10,11,10,11,11,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,11,10,10,10,10,10,10,10,10,10,10,10};
        static readonly string[] g128_90 =
            {"a08ea80879050a5e94da994",
            "59f3b48040ca089c81ee880",
            "e4070262802e31b7b17d3dc",
            "95cbcbaf032dc3d960bacc8",
            "c4d79b5dcc21161a254ffbc",
            "93fde9cdbf2622a70868424",
            "e73b888bb1b01167379ba28",
            "45a0d0a0f39a7ad2439949c",
            "759acef19444bcad79c4964",
            "71eb4dddf4f5ed9e2ea17e0",
            "80f0ad76fb247d6b4ca8d38",
            "184fff3aa1b82dc66640104",
            "ca4e320bb382ed14cbb1094",
            "52514447b90e25b9e459e28",
            "dd10c1666e071956bd0df38",
            "99c332a0b792a2da8ef1ba8",
            "7bd9f688e7ed402e231aaac",
            "00fcad76eb647d6a0ca8c38",
            "6ac8d0499c43b02eed78d70",
            "2c2c764baf795b4788db010",
            "0e907bf9e280d2624823dd0",
            "b857a6e315afd8c1c925e64",
            "8deb58e22d73a141cae3778",
            "22d3cb80d92d6ac132dfe08",
            "754763877b28c187746855c",
            "1d1bb7cf6953732e04ebca4",
            "2c65e0ea4466ab9f5e1deec",
            "6dc530ca37fc916d1f84870",
            "49bccbbee152355be7ac984",
            "e8387f3f4367cf45a150448",
            "8ce25e03d67d51091c81884",
            "b798012ffa40a93852752c8",
            "2e43307933adfca37adc3c8",
            "ca06e0a42ca1ec782d6c06c",
            "c02b762927556a7039e638c",
            "4a3e9b7d08b6807f8619fac",
            "45e8030f68997bb68544424",
            "7e79362c16773efc6482e30"};

        // ---- MSK40: (32,16)
        static readonly int[] colorder_msk40 = {4,1,2,3,0,8,6,10,13,28,20,23,17,15,27,25,16,12,18,19,7,21,22,11,24,5,26,14,9,29,30,31};
        static readonly int[,] Mn_msk40_ = {{1,6,13},{2,3,14},{4,8,15},{5,11,12},{7,10,16},{6,9,15},{1,11,16},{2,4,5},{3,7,9},{8,10,12},{8,13,14},{1,4,12},{2,6,10},{3,11,15},{5,9,14},{7,13,15},{12,14,16},{1,2,8},{3,5,6},{4,9,11},{1,7,14},{5,10,13},{3,4,16},{2,15,16},{6,7,12},{7,8,11},{1,9,10},{2,11,13},{3,12,13},{4,6,14},{1,5,15},{8,9,16}};
        static readonly int[,] Nm_msk40_ = {{1,7,12,18,21,27,31},{2,8,13,18,24,28,1},{2,9,14,19,23,29,1},{3,8,12,20,23,30,1},{4,8,15,19,22,31,1},{1,6,13,19,25,30,1},{5,9,16,21,25,26,1},{3,10,11,18,26,32,1},{6,9,15,20,27,32,1},{5,10,13,22,27,1,1},{4,7,14,20,26,28,1},{4,10,12,17,25,29,1},{1,11,16,22,28,29,1},{2,11,15,17,21,30,1},{3,6,14,16,24,31,1},{5,7,17,23,24,32,1}};
        static readonly int[] nrw40 = { 7, 6, 6, 6, 6, 6, 6, 6, 6, 5, 6, 6, 6, 6, 6, 6 };
        static readonly int[] g40 = { 0x4428, 0x5a6b, 0x1b04, 0x2c12, 0x60c4, 0x1071, 0xbe6a, 0x36dd,
                                      0xc580, 0xad9a, 0xeca2, 0x7843, 0x332e, 0xa685, 0x5906, 0x1efe };

        static readonly bool[,] gen144_v2_ = new bool[90, 38];   // gen(M,K) trasposta come in MSHV
        static readonly byte[,] gen40_ = new byte[16, 16];

        static MskLdpc()
        {
            const int K = 90, M = 38;
            for (int i = 0; i < M; ++i)
                for (int j = 0; j < 23; ++j)
                {
                    int istr = Convert.ToInt32(g128_90[i].Substring(j, 1), 16);
                    for (int jj = 0; jj < 4; jj++)
                    {
                        int icol = j * 4 + jj;
                        if (icol <= K - 1) gen144_v2_[icol, i] = (1 & (istr >> (3 - jj))) != 0;
                    }
                }
            for (int i = 0; i < 16; i++)
                for (int j = 0; j < 16; j++)
                    gen40_[j, i] = (byte)(1 & (g40[i] >> (15 - j)));
        }

        // approssimazione a tratti di atanh (come MSHV)
        static double platanh(double x)
        {
            double isign = +1.0, z = x;
            if (x < 0.0) { isign = -1.0; z = Math.Abs(x); }
            if (z <= 0.664) return x / 0.83;
            else if (z <= 0.9217) return isign * (z - 0.4064) / 0.322;
            else if (z <= 0.9951) return isign * (z - 0.8378) / 0.0524;
            else if (z <= 0.9998) return isign * (z - 0.9914) / 0.0012;
            else return isign * 7.0;
        }

        // CRC13 "augmented" di boost (polinomio 0x15D7), dati gia' completi degli zeri finali
        public static int crc13(byte[] data, int length)
        {
            const int POLY = 0x15D7;
            int rem = 0;
            for (int i = 0; i < length; i++)
                for (int b = 7; b >= 0; b--)
                {
                    int top = (rem >> 12) & 1;
                    rem = ((rem << 1) | ((data[i] >> b) & 1)) & 0x1FFF;
                    if (top != 0) rem ^= POLY;
                }
            return rem;
        }

        static int chkcrc13a(bool[] decoded)
        {
            byte[] i1Dec8BitBytes = new byte[12];
            for (int ibyte = 0; ibyte < 12; ibyte++)
            {
                int itmp = 0;
                for (int ibit = 0; ibit < 8; ibit++) itmp = (itmp << 1) + (decoded[ibyte * 8 + ibit] ? 1 : 0);
                i1Dec8BitBytes[ibyte] = (byte)itmp;
            }
            int ncrc13 = 0;
            for (int ibit = 0; ibit < 13; ibit++) ncrc13 = (ncrc13 << 1) + (decoded[77 + ibit] ? 1 : 0);
            i1Dec8BitBytes[9] = (byte)(i1Dec8BitBytes[9] & 248);
            i1Dec8BitBytes[10] = 0;
            i1Dec8BitBytes[11] = 0;
            int icrc13 = crc13(i1Dec8BitBytes, 12);
            return ncrc13 == icrc13 ? 0 : 1;
        }

        /// <summary>Decoder BP in dominio logaritmico del codice (128,90). Ritorna nharderror (-1 = fallito).</summary>
        public static int bpdecode128_90(double[] llr, int maxiterations, bool[] message77)
        {
            const int ncw = 3, N = 128, K = 90, M = N - K;
            double[,] toc_ = new double[M, 11];
            double[,] tov_ = new double[N, ncw];
            double[,] tanhtoc_ = new double[M, 11];
            double[] zn = new double[N];
            bool[] cw = new bool[N];
            bool[] decoded = new bool[K + 20];

            for (int j = 0; j < M; j++)
                for (int i = 0; i < nrw_msk144_128_90[j]; i++)
                    toc_[j, i] = llr[Nm_msk144_128_90_[j, i] - 1];
            int ncnt = 0, nclast = 0;

            for (int iter = 0; iter <= maxiterations; iter++)
            {
                for (int i = 0; i < N; i++)
                {
                    double sumt = 0.0;
                    for (int x = 0; x < ncw; x++) sumt += tov_[i, x];
                    zn[i] = llr[i] + sumt;
                    cw[i] = zn[i] > 0.0;
                }
                int ncheck = 0;
                for (int i = 0; i < M; i++)
                {
                    int sum = 0;
                    for (int x = 0; x < nrw_msk144_128_90[i]; x++) sum += cw[Nm_msk144_128_90_[i, x] - 1] ? 1 : 0;
                    if (sum % 2 != 0) ncheck++;
                }
                if (ncheck == 0)
                {
                    for (int i = 0; i < K; i++) decoded[i] = cw[i];
                    if (chkcrc13a(decoded) == 0)
                    {
                        for (int i = 0; i < 77; i++) message77[i] = decoded[i];
                        int count = 0;
                        for (int i = 0; i < N; i++)
                            if ((double)(2 * (cw[i] ? 1 : 0) - 1) * llr[i] < 0.0) count++;
                        return count;
                    }
                }
                if (iter > 0)
                {
                    int nd = ncheck - nclast;
                    if (nd < 0) ncnt = 0; else ncnt++;
                    if (ncnt >= 3 && iter >= 5 && ncheck > 10) return -1;
                }
                nclast = ncheck;

                for (int j = 0; j < M; j++)
                    for (int i = 0; i < nrw_msk144_128_90[j]; i++)
                    {
                        int ibj = Nm_msk144_128_90_[j, i] - 1;
                        toc_[j, i] = zn[ibj];
                        for (int kk = 0; kk < ncw; kk++)
                            if (Mn_msk144_128_90_[ibj, kk] - 1 == j) toc_[j, i] = toc_[j, i] - tov_[ibj, kk];
                    }
                for (int i = 0; i < M; i++)
                    for (int x = 0; x < nrw_msk144_128_90[i]; x++)   // in MSHV fino a 11: gli altri non si usano
                        tanhtoc_[i, x] = Math.Tanh(-toc_[i, x] / 2.0);
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < ncw; i++)
                    {
                        int ichk = Mn_msk144_128_90_[j, i] - 1;
                        double Tmn = 1.0;
                        for (int z = 0; z < nrw_msk144_128_90[ichk]; z++)
                            if (Nm_msk144_128_90_[ichk, z] - 1 != j) Tmn = Tmn * tanhtoc_[ichk, z];
                        tov_[j, i] = 2.0 * platanh(-Tmn);
                    }
            }
            return -1;
        }

        /// <summary>77 bit di messaggio (+ spazio fino a 90) -> parola di codice di 128 bit (CRC13 nei bit 77..89).</summary>
        public static void encode_128_90(bool[] message77, bool[] codeword)
        {
            const int K = 90, M = 38;
            byte[] i1MsgBytes = new byte[15];
            int c_77 = 0;
            for (int i = 0; i < 10; ++i)
            {
                int k = 0;
                for (int j = 0; j < 8; ++j) { k <<= 1; k |= message77[c_77] ? 1 : 0; c_77++; }
                i1MsgBytes[i] = (byte)k;
            }
            int ncrc13 = crc13(i1MsgBytes, 12);
            int pos = 77;
            for (int i = 0; i < 13; ++i) { message77[pos] = (1 & (ncrc13 >> (12 - i))) != 0; pos++; }
            for (int i = 0; i < M; ++i)
            {
                int nsum = 0;
                for (int j = 0; j < K; ++j) if (message77[j] && gen144_v2_[j, i]) nsum++;
                codeword[i + K] = nsum % 2 != 0;
            }
            for (int i = 0; i < K; ++i) codeword[i] = message77[i];
        }

        /// <summary>Decoder BP di MSK40 (32,16). Ritorna niterations (-1 = fallito); decoded: 16 bit.</summary>
        public static int bpdecode40(double[] llr, int maxiterations, byte[] decoded)
        {
            const int N = 32, M = 16, ncw = 3;
            double[,] tov_ = new double[N, 3];
            double[,] toc_ = new double[M, 7];
            double[,] tanhtoc_ = new double[M, 7];
            double[] zn = new double[N];
            byte[] cw = new byte[N];
            byte[] codeword = new byte[N];
            for (int j = 0; j < M; j++)
                for (int i = 0; i < nrw40[j]; i++) toc_[j, i] = llr[Nm_msk40_[j, i] - 1];
            for (int iter = 0; iter <= maxiterations; iter++)
            {
                for (int i = 0; i < N; i++)
                {
                    double sum = 0.0;
                    for (int x = 0; x < ncw; x++) sum += tov_[i, x];
                    zn[i] = llr[i] + sum;
                    cw[i] = (byte)(zn[i] > 0.0 ? 1 : 0);
                }
                int ncheck = 0;
                for (int i = 0; i < M; i++)
                {
                    int sum = 0;
                    for (int x = 0; x < nrw40[i]; x++) sum += cw[Nm_msk40_[i, x] - 1];
                    if (sum % 2 != 0) ncheck++;
                }
                if (ncheck == 0)
                {
                    for (int i = 0; i < N; i++) codeword[i] = cw[colorder_msk40[i]];
                    int cc = 0;
                    for (int i = M; i < N; i++) decoded[cc++] = codeword[i];
                    return iter;
                }
                for (int j = 0; j < M; j++)
                    for (int i = 0; i < nrw40[j]; i++)
                    {
                        int ibj = Nm_msk40_[j, i] - 1;
                        toc_[j, i] = zn[ibj];
                        for (int kk = 0; kk < ncw; kk++)
                            if (Mn_msk40_[ibj, kk] - 1 == j) toc_[j, i] = toc_[j, i] - tov_[ibj, kk];
                    }
                for (int i = 0; i < M; i++)
                    for (int x = 0; x < nrw40[i]; x++) tanhtoc_[i, x] = Math.Tanh(-toc_[i, x] / 2.0);
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < ncw; i++)
                    {
                        int ichk = Mn_msk40_[j, i] - 1;
                        double Tmn = 1.0;
                        for (int z = 0; z < nrw40[ichk]; z++)
                            if (Nm_msk40_[ichk, z] - 1 != j) Tmn = Tmn * tanhtoc_[ichk, z];
                        tov_[j, i] = 2.0 * platanh(-Tmn);
                    }
            }
            return -1;
        }

        /// <summary>16 bit di messaggio -> 32 bit di parola di codice MSK40 (colonne riordinate come MSHV).</summary>
        public static void encode_msk40(byte[] message, byte[] codeword)
        {
            byte[] itmp = new byte[32];
            for (int i = 0; i < 16; i++)
            {
                int nsum = 0;
                for (int j = 0; j < 16; j++) nsum = nsum + message[j] * gen40_[j, i];
                itmp[i] = (byte)(nsum % 2);
            }
            for (int i = 0; i < 16; i++) itmp[16 + i] = message[i];
            for (int i = 0; i < 32; i++) codeword[colorder_msk40[i]] = itmp[i];
        }
    }
}
