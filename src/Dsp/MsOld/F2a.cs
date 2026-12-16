// YA-PING - porting in C# di decoderpom.cpp (F2a::four2a_c2c / four2a_d2c) di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
// Adattatore delle chiamate four2a di MSHV su Fft.cs (stessa convenzione di FFTW, senza normalizzare).
using System.Numerics;

namespace YAPING.Dsp.MsOld
{
    internal sealed class F2a
    {
        Complex[] work = new Complex[16];

        Complex[] Work(int n)
        {
            if (work.Length < n) work = new Complex[n];
            return work;
        }

        /// <summary>FFT complessa sul posto di a[0..nfft-1]; isign -1 avanti, +1 indietro (iform 1).</summary>
        public void four2a_c2c(Complex[] a, int nfft, int isign, int iform)
        {
            FftPlan.Get(nfft).Transform(a, isign);
        }

        /// <summary>isign -1, iform 0: da reale a complessa (come MSHV restituisce solo a[0..nfft/2-1], senza Nyquist).
        /// isign +1, iform -1: da complessa (a[0..nfft/2]) a reale d[0..nfft-1].</summary>
        public void four2a_d2c(Complex[] a, double[] d, int nfft, int isign, int iform)
        {
            var p = FftPlan.Get(nfft);
            Complex[] w = Work(nfft);
            if (isign == -1 && iform == 0)
            {
                for (int i = 0; i < nfft; i++) w[i] = new Complex(d[i], 0.0);
                p.Transform(w, -1);
                int cfft = nfft / 2;
                for (int i = 0; i < cfft; i++) a[i] = w[i];
            }
            else if (isign == 1 && iform == -1)
            {
                int h = nfft / 2;
                // c2r di FFTW: si usano a[0..nfft/2], parti immaginarie di DC e Nyquist ignorate
                w[0] = new Complex(a[0].Real, 0.0);
                for (int k = 1; k < nfft; k++)
                {
                    if (k < h) w[k] = a[k];
                    else if (k == h && (nfft & 1) == 0) w[k] = new Complex(a[k].Real, 0.0);
                    else w[k] = Complex.Conjugate(w[nfft - k]);
                }
                p.Transform(w, 1);
                for (int i = 0; i < nfft; i++) d[i] = w[i].Real;
            }
        }
    }
}
