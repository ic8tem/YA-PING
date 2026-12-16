// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - geometria del meteor scatter, Hot A/B, attenuazione, efficienza dello sciame
//
// Ipotesi di base (articolo Cerrotta-Sartori, Radio Rivista 12/2026):
//  - lo sciame provoca scie ionizzate nello strato E; la quota tipica e' quella piu' frequente misurata
//    dal radar SKiYMET (circa 90 km);
//  - ellissoide WGS84 per le posizioni (dalla 1.8.24); le formule sferiche dell'articolo usano il raggio medio 6371,0088 km;
//  - Hot A / Hot B = incroci delle curve dove l'orizzonte (o il lobo elevato) di ciascuna stazione
//    incontra lo strato E.
// Efficienza: modello sperimentale a riflessione speculare (scia parallela alla direzione del radiante,
// tangente all'ellissoide con fuochi nelle due stazioni), pesata con la perdita di tratta delle scie
// sottodense (McKinley 1961) e con il seno dell'elevazione del radiante nel punto di riflessione.
using System;
using System.Collections.Generic;

namespace YAMS
{
    public class HotPoint
    {
        public string Label;
        public LatLon Pos;
        public double BearingFromHome, DistFromHome, BearingFromDx, DistFromDx, ElevFromHome;
        public double SideScatterDeg;   // scarto rispetto alla direzione diretta
        public bool InLobe;             // dentro il lobo principale dell'antenna (HPBW)
        public bool Recommended;        // lato consigliato dal calcolo dell'efficienza (disegnato in rosso)
    }

    public class PathModel
    {
        public LatLon Home, Dx, Mid;
        public double HomeAltKm, DxAltKm, LayerKm, MinElevDeg;
        public double DistKm, BearingHomeToDx, BearingDxToHome;
        public double ElevToMidDeg;          // elevazione verso il punto medio alla quota delle scie
        public HotPoint HotA, HotB;          // hot spot classici ai lati del punto medio (puntamento d'antenna)
        public HotPoint LimitA, LimitB;      // incroci delle curve d'orizzonte (articolo): limiti della zona comune
        public double HotRadiusKm;
        public static double HotSpotOffsetKm = 150;   // distanza degli hot spot dal punto medio scritta a mano (km)
        public static bool HotSpotAuto = true;        // distanza dalla tabella AMS (J. Richardson, riportata da DJ5HG)
        // Opzione (DJ5HG, "Die Geometrie von Meteorscatterverbindungen", 2004): con il radiante basso cadono meno
        // meteore per km2 (fattore sin El) ma le scie sono piu' lunghe (fino a 100 km utili) e soddisfano piu' spesso la
        // legge di riflessione. Con l'opzione accesa il peso del radiante diventa min(sin El, TrailDh/TrailMax).
        public static bool TrailLength = false;
        // Angolo beta tra la scia e il piano di propagazione (McKinley 1961, ITU-R P.843 eq. 3): il peso di ogni punto vale
        // 1 / [R1 R2 (R1+R2) (1 - cos^2(beta) sin^2(phi))]; beta = 0 (scia nel piano) da' il vecchio 1/cos^2(phi), le scie che
        // attraversano il piano pesano fino a 1/cos^2(phi) volte meno (10-15 dB sulle tratte di 600-2000 km).
        // Opzione, accesa di partenza (calcolo prudente: nessuna scia sopravvalutata); con beta i radianti lungo la tratta
        // prevalgono su quelli perpendicolari.
        public static bool BetaFactor = true;
        // YA-PING (IC8TEM 16/12/2026): la formula completa di McKinley con l'angolo beta ha senso con il radiante basso.
        // Con BetaElevLimit acceso il fattore beta vale solo se l'elevazione del radiante al punto medio della tratta e' al massimo
        // BetaMaxElevDeg (20 gradi di partenza, la sceglie l'utente); sopra, ogni scia pesa come se stesse nel piano (beta = 0).
        public static bool BetaElevLimit = true;
        public static double BetaMaxElevDeg = 20;
        Vec3 upMid; bool upMidOk;
        // vero se per un radiante in direzione s si usa il fattore beta
        bool BetaFor(Vec3 s)
        {
            if (!BetaFactor) return false;
            if (!BetaElevLimit) return true;
            if (!upMidOk) { upMid = Astro.Vec(Mid, 1); upMidOk = true; }
            double se = Math.Max(-1, Math.Min(1, s.Dot(upMid)));
            return Math.Asin(se) / Astro.D2R <= BetaMaxElevDeg;
        }
        public const double TrailDhKm = 15, TrailMaxKm = 100;

        // Frequenza della banda scelta (MHz): serve per il raggio iniziale della scia nel peso dei punti.
        public static double FreqMHz = 144;
        // Durata degli echi nel peso (McKinley 1961, ITU-R P.843 eq. 9): tau ~ lambda^2 sec^2(phi), quindi l'energia ricevuta
        // (potenza x durata) premia i punti radenti di un fattore 1/cos^2(phi). Stile aggressivo; spenta nello stile prudente.
        public static bool GrazingDuration = false;
        public const double GrazingMaxPhiDeg = 80;
        // Radiante sotto l'orizzonte del punto medio: i punti di riflessione lontani (fino a 900 km oltre le stazioni) hanno
        // un'altra verticale, quindi un radiante a -5/-10 gradi dal punto medio e' gia' alto per loro. Acceso: la tabella delle
        // direzioni scende fino a -20 gradi e ogni punto usa la sua elevazione. Stile aggressivo; spento nello stile prudente.
        public static bool BelowHorizon = false;
        public const double BelowHorizonDeg = -20;
        // Soglia di decodifica con l'indice di massa s (opzione, spenta): il numero di scie sopra una soglia fissa cresce come
        // potenza^(s-1), con s = 1 + 2,5 log10 r (r = indice di popolazione). Spenta = esponente 1 (cioe' s = 2, come prima).
        public static double MassExponent = 1.0;

        // Scarto d'antenna degli hot spot dalla direzione diretta in funzione della distanza (J. Richardson, AMS,
        // "Some Notes and Equations for Forward Scatter", riportata da DJ5HG): 13 gradi a 1000 km, 11 a 1250, 10 a 1500
        // e a 2000 km; sotto 1000 km 13 gradi, sopra 2000 km 10 gradi. La distanza dal punto medio e' (D/2) tan(scarto).
        static readonly double[] AmsKm = { 1000, 1250, 1500, 2000 }, AmsDeg = { 13, 11, 10, 10 };
        public static double AmsOffsetDeg(double distKm)
        {
            if (distKm <= AmsKm[0]) return AmsDeg[0];
            for (int i = 1; i < AmsKm.Length; i++)
                if (distKm <= AmsKm[i]) return AmsDeg[i - 1] + (AmsDeg[i] - AmsDeg[i - 1]) * (distKm - AmsKm[i - 1]) / (AmsKm[i] - AmsKm[i - 1]);
            return AmsDeg[AmsDeg.Length - 1];
        }
        public static double HotOffsetFor(double distKm)
        {
            if (!HotSpotAuto) return HotSpotOffsetKm;
            return Math.Max(20, distKm / 2 * Math.Tan(AmsOffsetDeg(distKm) * Astro.D2R));
        }
        public double HotOffsetKm;   // distanza usata per questa tratta

        // peso della direzione del radiante nel punto di riflessione (sel = sin dell'elevazione locale)
        static double RadiantWeight(double sel)
        {
            if (sel <= 0) return 0;
            return TrailLength ? Math.Min(sel, TrailDhKm / TrailMaxKm) : sel;
        }
        public bool Valid;
        public string Message = "";

        // Lobo verticale dell'antenna (IC8TEM): una direttiva fissata a 0° ha comunque il lobo principale qualche grado sopra
        // l'orizzonte (riflessione sul terreno) e irradia, con meno guadagno, anche sopra e sotto. Con LobePattern = true
        // l'"Elevazione lobo" e' il massimo del lobo: i punti di riflessione pesano con il diagramma verticale di ciascuna
        // stazione (spazio libero con larghezza VerticalHpbwDeg a -3 dB, dalla media VE7BQH/Kraus; sotto il massimo il
        // fattore del terreno sin^2(pi/2 * sin e / sin e0) scende a zero all'orizzonte). Con LobePattern = false
        // l'elevazione del lobo e' un limite netto: i punti sotto non contano (calcolo fino alla 1.8.0).
        public static bool LobePattern = true;
        public static double VerticalHpbwDeg = 30;

        public static double LobeGain(double elDeg, double lobeDeg)
        {
            if (elDeg < 0) return 0;
            double h = Math.Max(5, VerticalHpbwDeg);
            double g = Math.Max(0.01, Math.Pow(10, -1.2 * (elDeg / h) * (elDeg / h)));   // spazio libero, antenna orizzontale; fondo -20 dB
            if (lobeDeg > 0.05 && elDeg < lobeDeg)
            {
                double x = Math.Sin(Math.PI / 2 * Math.Sin(elDeg * Astro.D2R) / Math.Sin(lobeDeg * Astro.D2R));
                g *= x * x;
            }
            return g;
        }

        // campo di efficienza in funzione della direzione del radiante (riferimento: punto medio)
        public const double AzStep = 5.0, ElStep = 2.5;
        public int NAz = 72, NEl = 37;
        double elMin = 0;   // elevazione (al punto medio) della prima riga della tabella: 0, oppure -20 gradi con BelowHorizon
        double[,] effField, leftField;
        double fieldMax = 1;
        bool fieldBuilt;
        public int SamplePoints;
        // somma dei pesi dei punti: limite superiore del massimo della tabella delle direzioni (fieldMax <= WeightSum),
        // perche' Weight <= W, exp(...) <= 1 e il peso del radiante <= 1
        public double WeightSum;
        public double FieldMax { get { EnsureField(); return fieldMax; } }

        // W, Wb: pesi di distanza e angolo (con il lobo); A1: fattore del raggio iniziale; D: premio della durata (1/cos^2 phi o 1)
        struct Sample { public Vec3 Up, N, P, Pn; public LatLon Ll; public double W, Wb, S2, A1, D; public bool Left; }
        List<Sample> samples = new List<Sample>();

        // Rifrazione troposferica (facoltativa): profili sopra le due stazioni; null = raggi diritti (di partenza, prudente)
        public static RefrProfile RefrHomeProfile, RefrDxProfile;
        public static LatLon RefrHomeAt, RefrDxAt;   // la rifrazione vale solo per la tratta di quei due punti (non per GRAVES)
        Func<double, double> refrHome, refrDx;
        public double RefrRangeGainKm, RefrCorrMidDeg;   // per il resoconto: portata in piu' e correzione verso il punto medio

        public static PathModel Build(LatLon home, double homeAltKm, LatLon dx, double dxAltKm, double layerKm, double minElevDeg)
        {
            return Build(home, homeAltKm, dx, dxAltKm, layerKm, minElevDeg, true);
        }

        // field = false: la tabella dell'efficienza per direzione (la parte piu' pesante) si calcola solo quando serve (EnsureField)
        public static PathModel Build(LatLon home, double homeAltKm, LatLon dx, double dxAltKm, double layerKm, double minElevDeg, bool field)
        {
            PathModel m = new PathModel();
            m.Home = home; m.Dx = dx; m.HomeAltKm = homeAltKm; m.DxAltKm = dxAltKm;
            m.LayerKm = layerKm; m.MinElevDeg = minElevDeg;
            m.DistKm = Astro.DistanceKm(home, dx);
            if (m.DistKm < 50) { m.Message = Lang.T("Tratta troppo corta"); return m; }
            m.BearingHomeToDx = Astro.Bearing(home, dx);
            m.BearingDxToHome = Astro.Bearing(dx, home);
            m.Mid = Astro.Destination(home, m.BearingHomeToDx, m.DistKm / 2);
            if (RefrHomeProfile != null && RefrDxProfile != null && Astro.DistanceKm(home, RefrHomeAt) < 30 && Astro.DistanceKm(dx, RefrDxAt) < 30)
            {
                m.refrHome = Refraction.Correction(RefrHomeProfile, homeAltKm, layerKm);
                m.refrDx = Refraction.Correction(RefrDxProfile, dxAltKm, layerKm);
            }
            m.ElevToMidDeg = MsGeometry.ElevationArticle(m.DistKm / 2, layerKm, homeAltKm);
            if (m.refrHome != null)
            {
                double c = m.refrHome(m.ElevToMidDeg);
                m.RefrCorrMidDeg = double.IsNaN(c) ? 0 : c;
                m.ElevToMidDeg += m.RefrCorrMidDeg;
            }
            m.ComputeHot();
            m.BuildSamples();
            if (field) m.BuildField();
            m.Valid = true;
            return m;
        }

        void ComputeHot()
        {
            HotRadiusKm = MsGeometry.LayerRangeKm(LayerKm, LobePattern ? 0 : MinElevDeg, HomeAltKm);
            if (refrHome != null)
            {
                double e0 = LobePattern ? 0 : MinElevDeg;
                double rr = (Refraction.LayerRangeKm(RefrHomeProfile, HomeAltKm, LayerKm, e0) + Refraction.LayerRangeKm(RefrDxProfile, DxAltKm, LayerKm, e0)) / 2;
                RefrRangeGainKm = rr - HotRadiusKm;
                HotRadiusKm = rr;
            }
            // Hot spot classici: a HotSpotOffsetKm ai lati del punto medio, perpendicolari alla tratta (A a sinistra, B a destra)
            double bMid = Astro.Bearing(Mid, Dx);
            HotOffsetKm = HotOffsetFor(DistKm);
            HotA = MakeHot(Astro.Destination(Mid, bMid - 90, HotOffsetKm), "Hot A");
            HotB = MakeHot(Astro.Destination(Mid, bMid + 90, HotOffsetKm), "Hot B");
            // Limiti della zona comune (articolo): incroci delle curve dove l'orizzonte di ciascuna stazione incontra lo strato E
            LatLon p1, p2;
            if (!MsGeometry.SmallCircleIntersect(Home, Dx, HotRadiusKm / Astro.R, out p1, out p2))
            {
                Message = Lang.T("Tratta piu' lunga del doppio della portata alla quota delle scie: le due stazioni non vedono una zona comune dello strato E.");
                LimitA = null; LimitB = null; return;
            }
            Vec3 h = Astro.Vec(Home, 1), d = Astro.Vec(Dx, 1);
            Vec3 nrm = h.Cross(d);
            bool p1Left = Astro.Vec(p1, 1).Dot(nrm) > 0;
            LimitA = MakeHot(p1Left ? p1 : p2, "Limite A");
            LimitB = MakeHot(p1Left ? p2 : p1, "Limite B");
        }

        HotPoint MakeHot(LatLon p, string label)
        {
            HotPoint hp = new HotPoint();
            hp.Label = label; hp.Pos = p;
            hp.BearingFromHome = Astro.Bearing(Home, p); hp.DistFromHome = Astro.DistanceKm(Home, p);
            hp.BearingFromDx = Astro.Bearing(Dx, p); hp.DistFromDx = Astro.DistanceKm(Dx, p);
            hp.ElevFromHome = MsGeometry.ElevationArticle(hp.DistFromHome, LayerKm, HomeAltKm);
            if (refrHome != null) { double c = refrHome(hp.ElevFromHome); if (!double.IsNaN(c)) hp.ElevFromHome += c; }
            hp.SideScatterDeg = Astro.Norm180(hp.BearingFromHome - BearingHomeToDx);
            return hp;
        }

        void BuildSamples()
        {
            samples.Clear();
            double step = 15.0;
            Vec3 pa = Astro.Ecef(Home, HomeAltKm), pb = Astro.Ecef(Dx, DxAltKm);
            Vec3 ua = Astro.Vec(Home, 1), ub = Astro.Vec(Dx, 1);   // verticali locali (normali all'ellissoide)
            double bm = Astro.Bearing(Mid, Dx);
            double maxCross = Math.Min(1500, HotRadiusKm + 100);
            // fattore del raggio iniziale a1 = exp(-8 pi^2 r0^2 cos^2 phi / lambda^2) (P.843 eq. 7), r0 alla quota degli echi della banda
            double lam = 299.792458 / Math.Max(1, FreqMHz), r0 = MsGeometry.InitialRadiusM(MsGeometry.EchoHeightKm(FreqMHz));
            double a1k = 8 * Math.PI * Math.PI * r0 * r0 / (lam * lam);
            for (double u = -DistKm / 2 - 900; u <= DistKm / 2 + 900; u += step)
            {
                LatLon q = u >= 0 ? Astro.Destination(Mid, bm, u) : Astro.Destination(Mid, bm + 180, -u);
                // direzione locale della tratta nel punto q (verso il corrispondente)
                double bq = u < DistKm / 2 - 1 ? Astro.Bearing(q, Dx) : Astro.Norm360(Astro.Bearing(q, Home) + 180);
                for (double v = -maxCross; v <= maxCross; v += step)
                {
                    LatLon p = v >= 0 ? Astro.Destination(q, bq + 90, v) : Astro.Destination(q, bq - 90, -v);
                    Vec3 P = Astro.Ecef(p, LayerKm);
                    Vec3 ra = P - pa, rb = P - pb;
                    double Ra = ra.Length, Rb = rb.Length;
                    double ea = Math.Asin(ra.Dot(ua) / Ra) / Astro.D2R;
                    double eb = Math.Asin(rb.Dot(ub) / Rb) / Astro.D2R;
                    if (refrHome != null)
                    {
                        // elevazione apparente: il punto si vede piu' alto; sotto l'orizzonte rifratto non si vede
                        double ca = refrHome(ea), cb = refrDx(eb);
                        ea = double.IsNaN(ca) ? -1 : ea + ca;
                        eb = double.IsNaN(cb) ? -1 : eb + cb;
                    }
                    double gl = 1;
                    if (LobePattern)
                    {
                        if (ea < 0 || eb < 0) continue;   // oltre l'orizzonte geometrico
                        gl = LobeGain(ea, MinElevDeg) * LobeGain(eb, MinElevDeg);
                        if (gl < 1e-6) continue;
                    }
                    else if (ea < MinElevDeg || eb < MinElevDeg) continue;
                    Vec3 na = ra * (-1.0 / Ra), nb = rb * (-1.0 / Rb);
                    Vec3 n = (na + nb).Unit;
                    double phi = Math.Acos(Math.Max(-1, Math.Min(1, na.Dot(nb)))) / 2.0;
                    phi = Math.Min(phi, 85 * Astro.D2R);
                    double cp = Math.Cos(phi);
                    Sample s = new Sample();
                    s.Up = Astro.Vec(p, 1); s.N = n; s.P = P; s.Ll = p;   // verticale geodetica (normale all'ellissoide) nel punto
                    s.W = gl * 1e9 / (Ra * Rb * (Ra + Rb) * cp * cp);
                    s.Wb = gl * 1e9 / (Ra * Rb * (Ra + Rb)); s.S2 = 1 - cp * cp;
                    s.A1 = a1k > 0 ? Math.Exp(-a1k * cp * cp) : 1;
                    // premio limitato a phi = 80 gradi (x33, +15 dB): oltre, la durata e' limitata dalla lunghezza utile della scia
                    // e dalla diffusione, e pochi punti quasi radenti non devono dominare la tabella
                    double cd = Math.Max(cp, Math.Cos(GrazingMaxPhiDeg * Astro.D2R));
                    s.D = GrazingDuration ? 1 / (cd * cd) : 1;
                    Vec3 pn = na.Cross(nb); double pl = pn.Length;
                    s.Pn = pl > 1e-12 ? pn * (1.0 / pl) : n;
                    s.Left = v < 0;
                    samples.Add(s);
                }
            }
            SamplePoints = samples.Count;
            // limite superiore del massimo della tabella: Weight <= W, gaussiana <= 1, peso del radiante <= 1
            double ws = 0; for (int i = 0; i < samples.Count; i++) ws += Power(samples[i].W * samples[i].A1) * samples[i].D;
            WeightSum = ws;
        }

        // peso del punto per una scia diretta come s (verso il radiante): con BetaFactor dipende dall'angolo tra la scia e il piano A-P-B
        static double Weight(Sample sm, Vec3 s, bool beta)
        {
            if (!beta) return sm.W;
            double sb = s.Dot(sm.Pn);                  // seno di beta
            double den = 1 - (1 - sb * sb) * sm.S2;    // 1 - cos^2(beta) sin^2(phi)
            return sm.Wb / Math.Max(den, 1e-6);
        }

        static double Power(double p) { return MassExponent == 1.0 ? p : Math.Pow(p, MassExponent); }

        // contributo di un punto per una scia diretta come s (senza normalizzazione)
        static double Contribution(Sample sm, Vec3 s, double sel, double k, bool beta)
        {
            const double sig2 = 2 * 0.05 * 0.05;
            return Power(Weight(sm, s, beta) * sm.A1) * sm.D * Math.Exp(-k * k / sig2) * sel;
        }

        double Score(Vec3 s, out double left)
        {
            double tot = 0; left = 0;
            bool beta = BetaFor(s);
            for (int i = 0; i < samples.Count; i++)
            {
                Sample sm = samples[i];
                double sel = RadiantWeight(s.Dot(sm.Up));
                if (sel <= 0) continue;
                double k = s.Dot(sm.N);
                double c = Contribution(sm, s, sel, k, beta);
                tot += c;
                if (sm.Left) left += c;
            }
            return tot;
        }

        // ---- accesso ai singoli punti di riflessione (zone PREV in pianta e vista in sezione) ----
        public LatLon SampleLatLon(int i) { return samples[i].Ll; }
        public Vec3 SamplePos(int i) { return samples[i].P; }       // posizione ECEF alla quota delle scie (km)
        public Vec3 SampleUp(int i) { return samples[i].Up; }
        public bool SampleLeft(int i) { return samples[i].Left; }

        // Contributo di ciascun punto all'efficienza per un radiante in direzione s:
        // la somma dei valori restituiti e' l'efficienza in % (stessa normalizzazione di Efficiency).
        public double[] Contributions(Vec3 s)
        {
            EnsureField();
            return ContributionsCore(s, fieldMax);
        }

        // Come Contributions ma senza dividere per il massimo della tabella (non serve calcolarla): valori in scala arbitraria
        public double[] ContributionsRaw(Vec3 s) { return ContributionsCore(s, 1.0); }

        double[] ContributionsCore(Vec3 s, double norm)
        {
            double[] c = new double[samples.Count];
            if (!Valid) return c;
            bool beta = BetaFor(s);
            for (int i = 0; i < samples.Count; i++)
            {
                Sample sm = samples[i];
                double sel = RadiantWeight(s.Dot(sm.Up));
                if (sel <= 0) continue;
                double k = s.Dot(sm.N);
                c[i] = 100.0 * Contribution(sm, s, sel, k, beta) / norm;
            }
            return c;
        }

        public void EnsureField() { if (!fieldBuilt) BuildField(); }

        void BuildField()
        {
            fieldBuilt = true;
            elMin = BelowHorizon ? BelowHorizonDeg : 0;
            NEl = (int)Math.Round((90 - elMin) / ElStep) + 1;
            effField = new double[NAz, NEl]; leftField = new double[NAz, NEl];
            fieldMax = 1e-30;
            for (int i = 0; i < NAz; i++)
                for (int j = 0; j < NEl; j++)
                {
                    Vec3 s = Astro.FromAltAz(Mid, i * AzStep, elMin + j * ElStep);
                    double l;
                    double v = Score(s, out l);
                    effField[i, j] = v; leftField[i, j] = l;
                    if (v > fieldMax) fieldMax = v;
                }
        }

        // Efficienza 0..100 % per un radiante in direzione s (versore terra fissa).
        // leftFrac = frazione delle riflessioni dal lato A (sinistra della tratta).
        public double Efficiency(Vec3 s, out double leftFrac)
        {
            leftFrac = 0.5;
            if (!Valid) return 0;
            EnsureField();
            double az, el; Astro.AltAz(Mid, s, out az, out el);
            if (el <= elMin) return 0;
            double fi = az / AzStep, fj = (el - elMin) / ElStep;
            int i0 = (int)Math.Floor(fi), j0 = (int)Math.Floor(fj);
            double ti = fi - i0, tj = fj - j0;
            int i1 = (i0 + 1) % NAz; i0 = i0 % NAz;
            int j1 = Math.Min(j0 + 1, NEl - 1); j0 = Math.Min(j0, NEl - 1);
            double v = Bil(effField, i0, i1, j0, j1, ti, tj);
            double l = Bil(leftField, i0, i1, j0, j1, ti, tj);
            leftFrac = v > 0 ? l / v : 0.5;
            return Math.Max(0, Math.Min(100, 100.0 * v / fieldMax));
        }

        // Meta' dell'angolo di scattering (gradi) in un punto alla quota delle scie: 0 = backscatter (radar), verso 90 = radente
        public double HalfScatterAngleDeg(LatLon p)
        {
            Vec3 pa = Astro.Ecef(Home, HomeAltKm), pb = Astro.Ecef(Dx, DxAltKm), P = Astro.Ecef(p, LayerKm);
            Vec3 na = (pa - P).Unit, nb = (pb - P).Unit;
            return Math.Acos(Math.Max(-1, Math.Min(1, na.Dot(nb)))) / 2.0 / Astro.D2R;
        }

        // Efficienza in dB riferita al riferimento fisso di DJ5HG (MS-Geometrie, 2004): 0 dB = massimo di una tratta
        // nord-sud di 1000 km a cavallo dell'equatore con il radiante sull'equatore celeste (0 h, 0 gradi) all'equinozio,
        // cioe' il radiante che dal punto medio percorre il cerchio est-ovest per lo zenit. Stessa quota e stessi pesi della tratta.
        static double refRaw = double.NaN; static string refKey = "";
        double ReferenceRaw()
        {
            string key = LayerKm.ToString("F2") + "|" + MinElevDeg.ToString("F2") + "|" + TrailLength + "|" + BetaFactor + "|" + LobePattern + "|" + VerticalHpbwDeg.ToString("F1")
                + "|" + FreqMHz.ToString("F1") + "|" + GrazingDuration + "|" + MassExponent.ToString("F2") + "|" + MsGeometry.InitialRadiusFactor + "|" + MsGeometry.RadarHeightKm.ToString("F1");
            if (refKey == key && !double.IsNaN(refRaw)) return refRaw;
            PathModel r = new PathModel();
            r.Home = Astro.Destination(new LatLon(0, 0), 180, 500); r.Dx = Astro.Destination(new LatLon(0, 0), 0, 500); r.HomeAltKm = 0; r.DxAltKm = 0;   // 1000 km sull'ellissoide
            r.LayerKm = LayerKm; r.MinElevDeg = MinElevDeg; r.DistKm = Astro.DistanceKm(r.Home, r.Dx);
            r.BearingHomeToDx = Astro.Bearing(r.Home, r.Dx); r.Mid = new LatLon(0, 0);
            r.HotRadiusKm = MsGeometry.LayerRangeKm(LayerKm, LobePattern ? 0 : MinElevDeg, 0);
            r.BuildSamples();
            double best = 1e-30, l;
            for (double el = 1; el <= 90; el += 1)
            {
                best = Math.Max(best, r.Score(Astro.FromAltAz(r.Mid, 90, el), out l));
                best = Math.Max(best, r.Score(Astro.FromAltAz(r.Mid, 270, el), out l));
            }
            refRaw = best; refKey = key;
            return refRaw;
        }

        public double AbsoluteDb(Vec3 s)
        {
            if (!Valid) return double.NaN;
            double l, v = Score(s, out l);
            if (v <= 0) return double.NegativeInfinity;
            return 10 * Math.Log10(v / ReferenceRaw());
        }

        // direzione d'antenna dalla mia stazione: media dei rilevamenti dei punti di riflessione pesata con il loro contributo
        public double WeightedBearingFromHome(Vec3 s)
        {
            double[] c = Contributions(s);
            double sx = 0, sy = 0;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] <= 0) continue;
                double b = Astro.Bearing(Home, samples[i].Ll) * Astro.D2R;
                sx += c[i] * Math.Sin(b); sy += c[i] * Math.Cos(b);
            }
            if (sx == 0 && sy == 0) return double.NaN;
            return Astro.Norm360(Math.Atan2(sx, sy) / Astro.D2R);
        }

        static double Bil(double[,] f, int i0, int i1, int j0, int j1, double ti, double tj)
        {
            return f[i0, j0] * (1 - ti) * (1 - tj) + f[i1, j0] * ti * (1 - tj) + f[i0, j1] * (1 - ti) * tj + f[i1, j1] * ti * tj;
        }
    }

    public static class MsGeometry
    {
        public const double ElectronRadius = 2.8179403e-15;  // m

        // Formula dell'elevazione dell'articolo (Immagine 7):
        // e = 90 - 57,3 * arctan[ (r tan x + (H - r(1-cos x)/cos x) sin x) / (H - r(1-cos x)/cos x - h sin x) ]
        // x = distanza dallo scatter point / r. Si usa atan2 per avere valori negativi oltre l'orizzonte.
        public static double ElevationArticle(double distKm, double scatterHeightKm, double stationAltKm)
        {
            double r = Astro.R, x = distKm / r;
            double a = scatterHeightKm - r * (1 - Math.Cos(x)) / Math.Cos(x);
            double num = r * Math.Tan(x) + a * Math.Sin(x);
            double den = a - stationAltKm * Math.Sin(x);
            return 90.0 - Math.Atan2(num, den) / Astro.D2R;
        }

        // Distanza a terra (km) alla quale un raggio con elevazione elevDeg raggiunge la quota H
        public static double LayerRangeKm(double layerKm, double elevDeg, double stationAltKm)
        {
            double e = elevDeg * Astro.D2R;
            double arg = (Astro.R + stationAltKm) * Math.Cos(e) / (Astro.R + layerKm);
            double x = Math.PI / 2 - e - Math.Asin(Math.Max(-1, Math.Min(1, arg)));
            return x * Astro.R;
        }

        // Intersezione di due cerchi minori di uguale raggio angolare centrati in a e b
        public static bool SmallCircleIntersect(LatLon a, LatLon b, double radiusRad, out LatLon p1, out LatLon p2)
        {
            p1 = new LatLon(); p2 = new LatLon();
            Vec3 va = Astro.Vec(a, 1), vb = Astro.Vec(b, 1);
            double c = Math.Cos(radiusRad), ab = va.Dot(vb), den = 1 - ab * ab;
            if (den < 1e-12) return false;
            double x = (c - c * ab) / den, y = (c - c * ab) / den;
            Vec3 p0 = va * x + vb * y;
            Vec3 n = va.Cross(vb);
            double q = 1 - p0.Dot(p0);
            if (q < 0) return false;
            double t = Math.Sqrt(q / n.Dot(n));
            p1 = Astro.ToLatLon(p0 + n * t);
            p2 = Astro.ToLatLon(p0 - n * t);
            return true;
        }

        // Attenuazione di tratta (dB) per una scia sottodensa, McKinley (1961) e ITU-R P.843, sin(alfa) = 1:
        // L = 10 log10[ 16 pi^2 R1 R2 (R1+R2) (1 - cos^2(beta) sin^2(phi)) / (lambda^3 q^2 re^2) ] - 10 log10(a1)  (guadagni d'antenna esclusi)
        // beta = angolo tra la scia e il piano di propagazione (0 = scia nel piano, caso piu' favorevole);
        // a1 = exp[-8 pi^2 r0^2 / (lambda^2 sec^2 phi)] = fattore del raggio iniziale della scia (P.843 eq. 7), r0 dalla quota (eq. 4).
        public static double PathLossDb(LatLon home, double homeAltKm, LatLon dx, double dxAltKm, LatLon scatter, double layerKm, double freqMHz, double qPerM)
        {
            return PathLossDb(home, homeAltKm, dx, dxAltKm, scatter, layerKm, freqMHz, qPerM, 0, true);
        }

        public static double PathLossDb(LatLon home, double homeAltKm, LatLon dx, double dxAltKm, LatLon scatter, double layerKm, double freqMHz, double qPerM,
                                        double betaDeg, bool initialRadius)
        {
            Vec3 pa = Astro.Ecef(home, homeAltKm), pb = Astro.Ecef(dx, dxAltKm);
            Vec3 P = Astro.Ecef(scatter, layerKm);
            Vec3 ra = pa - P, rb = pb - P;
            double R1 = ra.Length * 1000, R2 = rb.Length * 1000;
            double phi = Math.Acos(Math.Max(-1, Math.Min(1, ra.Unit.Dot(rb.Unit)))) / 2.0;
            phi = Math.Min(phi, 85 * Astro.D2R);
            double lambda = 299.792458 / freqMHz;
            double sp = Math.Sin(phi), cb = Math.Cos(betaDeg * Astro.D2R);
            double lin = 16 * Math.PI * Math.PI * R1 * R2 * (R1 + R2) * (1 - cb * cb * sp * sp)
                         / (Math.Pow(lambda, 3) * qPerM * qPerM * ElectronRadius * ElectronRadius);
            double L = 10 * Math.Log10(lin);
            if (initialRadius) L += InitialRadiusLossDb(EchoHeightKm(freqMHz), freqMHz, phi / Astro.D2R);
            return L;
        }

        // ITU-R P.843 eq. 15: quota media delle scie che danno eco alla frequenza f (MHz): h = 124 - 17 log10 f (km).
        // Il raggio iniziale si valuta a questa quota: e' li' che arrivano gli echi a quella frequenza (a 102 km fissi
        // il fattore a 432 MHz varrebbe decine di dB, cioe' nessun eco).
        public static double ItuMeanHeightKm(double freqMHz) { return 124 - 17 * Math.Log10(freqMHz); }

        // Quota degli echi alla frequenza f: dal radar di Collm (misura del giorno, circa 36 MHz) riportata alla banda con la
        // pendenza della P.843 (-17 km per decade di frequenza); senza la misura del radar, la quota media ITU.
        public static double RadarHeightKm = double.NaN, RadarFreqMHz = 36.2;
        public static double EchoHeightKm(double freqMHz)
        {
            if (double.IsNaN(RadarHeightKm) || RadarHeightKm <= 0) return ItuMeanHeightKm(freqMHz);
            return RadarHeightKm - 17 * Math.Log10(Math.Max(1, freqMHz) / RadarFreqMHz);
        }

        // ITU-R P.843 eq. 4: raggio iniziale della scia (m) dalla quota (km): log10 r0 = 0,035 h - 3,45
        public static double InitialRadiusItuM(double hKm) { return Math.Pow(10, 0.035 * hKm - 3.45); }

        // moltiplicatore del raggio iniziale scelto dall'utente: 2 = Stober et al. 2021 (CMOR, 85-95 km: r0 di 0,5-2 m,
        // per lo piu' 1-1,5 m, circa il doppio delle misure precedenti; valore prudente, di partenza), 1 = ITU-R P.843, 0 = escluso
        public static double InitialRadiusFactor = 2.0;

        // raggio iniziale usato nel calcolo (m)
        public static double InitialRadiusM(double hKm) { return InitialRadiusFactor * InitialRadiusItuM(hKm); }

        // perdita (dB, positiva) dovuta al raggio iniziale: -10 log10 a1, a1 = exp[-8 pi^2 r0^2 cos^2(phi) / lambda^2]
        public static double InitialRadiusLossDb(double hKm, double freqMHz, double phiDeg)
        {
            double r0 = InitialRadiusM(hKm), lambda = 299.792458 / freqMHz, c = Math.Cos(Math.Min(phiDeg, 85) * Astro.D2R);
            return 10 * Math.Log10(Math.E) * 8 * Math.PI * Math.PI * r0 * r0 * c * c / (lambda * lambda);
        }

        // quota minima delle scie (km) perche' il punto medio di una tratta di distKm sia sopra l'orizzonte delle due stazioni
        public static double MinLayerForPathKm(double distKm, double stationAltKm)
        {
            double lo = 0, hi = 2000;
            if (ElevationArticle(distKm / 2, hi, stationAltKm) < 0) return double.NaN;
            for (int i = 0; i < 60; i++) { double m = (lo + hi) / 2; if (ElevationArticle(distKm / 2, m, stationAltKm) >= 0) hi = m; else lo = m; }
            return hi;
        }

        // ---- Antenna Yagi ----
        // Guadagno da lunghezza del boom: retta media delle tabelle VE7BQH (circa 60 Yagi per banda, guadagni NEC),
        // regressione G(dBi) = a + b log10(L/lambda), con la banda piu' vicina:
        //   50 MHz  (f < 100 MHz)      G = 11,67 + 7,36 log10(L/lambda)   campione 0,3-5 lambda,  scarto tipo 0,25 dB
        //   144 MHz (100-300 MHz)      G = 11,31 + 8,27 log10(L/lambda)   campione 0,75-8,9 lambda, scarto tipo 0,15 dB
        //   432 MHz (f > 300 MHz)      G = 11,03 + 8,68 log10(L/lambda)   campione 1,8-16 lambda, scarto tipo 0,17 dB
        // (dxmaps.com/VE7BQH6.html, dxmaps.com/VE7BQH.html, atlas.dxmaps.com/VE7BQH70.html).
        public static double YagiGainDbi(double boomM, double freqMHz)
        {
            double lam = 299.792458 / freqMHz;
            double bl = Math.Max(0.3, boomM / lam);
            if (freqMHz < 100) return 11.67 + 7.36 * Math.Log10(bl);
            if (freqMHz <= 300) return 11.31 + 8.27 * Math.Log10(bl);
            return 11.03 + 8.68 * Math.Log10(bl);
        }

        // Intervallo di lunghezze (in lambda) del campione VE7BQH usato per la banda: fuori la stima e' poco precisa.
        public static bool YagiInSample(double boomM, double freqMHz)
        {
            double bl = boomM * freqMHz / 299.792458;
            if (freqMHz < 100) return bl >= 0.3 && bl <= 5;
            if (freqMHz <= 300) return bl >= 0.75 && bl <= 8.9;
            return bl >= 1.8 && bl <= 16;
        }

        // Curva storica di G. Hoch DL6WU, "Extremely Long Yagi Antennas", VHF Communications 3/1982, fig. 1
        // (misure a 432 e 1296 MHz, 2,35 dB per ottava, riferimento EIA 7,7 dBd, precisione 0,5 dB):
        // G = 9,2 + 7,81 log10(L/lambda) dBd = 11,35 + 7,81 log10(L/lambda) dBi. W8IO la riporta come
        // 7,773 log10(L/lambda) + 11,43 dBi (meno di 0,1 dB di differenza). Solo per confronto nel resoconto.
        public static double YagiGainDl6wuDbi(double boomM, double freqMHz)
        {
            double bl = Math.Max(0.3, boomM * freqMHz / 299.792458);
            return 11.35 + 7.81 * Math.Log10(bl);
        }

        // Apertura a -3 dB dal guadagno. Regola di Kraus G = 41253 / (thetaE x thetaH); con lobo circolare
        // thetaK = sqrt(41253/G). Le simulazioni NEC delle Yagi DL6WU (W4RNL, "Appreciating DL6WU Wide-Band
        // Long-Boom Yagi Design" e "Long-Boom Yagi Rules of Thumb") mostrano che Kraus allarga il lobo del 5-10 %:
        // piano orizzontale (E, azimut con polarizzazione orizzontale) = 0,93 x thetaK. Per il piano verticale (H)
        // si tiene thetaK senza correzione: sulle Yagi lunghe H e' di poco piu' largo di E (14 lambda: 18,4/18,8 gradi
        // simulati, Kraus 19,5). Regole approssimate, ricavate da poche antenne DL6WU.
        public const double HpbwECorrection = 0.93;

        public static double HpbwKrausDeg(double gainDbi)
        {
            return Math.Sqrt(41253.0 / Math.Pow(10, gainDbi / 10.0));
        }

        // lobo orizzontale (piano E): quello usato per il puntamento in azimut e per gli Hot nel lobo
        public static double HpbwFromGainDeg(double gainDbi)
        {
            return HpbwECorrection * HpbwKrausDeg(gainDbi);
        }

        // lobo verticale (piano H): Kraus senza correzione
        public static double HpbwVerticalDeg(double gainDbi)
        {
            return HpbwKrausDeg(gainDbi);
        }

        // Regole sperimentali SM6FHZ (VUSHF 2025): numero/intensita' ~ lambda^3, durata ~ lambda^2
        // giudizio classico della geometria (regola dei radioamatori: radiante alto e di traverso alla tratta), al punto medio.
        // 0 = radiante sotto l'orizzonte, 1 = marginale (sotto 15° o sopra 70°, oppure a meno di 30° dalla direzione della tratta),
        // 2 = buono, 3 = migliore (15-70° e a piu' di 60° dalla direzione della tratta). Soglie come in meteor-mcp (qso-graph, 2026).
        public static int ClassicVerdict(double radAzDeg, double radElDeg, double pathBearingDeg)
        {
            if (radElDeg <= 0) return 0;
            double off = Math.Abs(Astro.Norm180(radAzDeg - pathBearingDeg));
            if (off > 90) off = 180 - off;
            bool elOk = radElDeg >= 15 && radElDeg <= 70;
            if (!elOk || off < 30) return 1;
            return off > 60 ? 3 : 2;
        }

        // esponente k della traslazione di frequenza dall'indice di popolazione r: s = 1 + 2,5 log10 r, k = 1,5 (s - 1) = 3,75 log10 r
        // (numero di scie sopra soglia fissa ~ lambda^(1,5 (s-1)); IZ5TEK, OH5IY). Fuori da 1,5-4 il valore di r non e' plausibile: NaN.
        public static double KFromPopIndex(double r)
        {
            if (double.IsNaN(r) || r < 1.5 || r > 4) return double.NaN;
            return 3.75 * Math.Log10(r);
        }

        public static double CountScale(double fromMHz, double toMHz, double exponent)
        {
            return Math.Pow(fromMHz / toMHz, exponent);
        }

        // durata dei ping: false = teorica, lambda^2 (McKinley; SM6FHZ), valore prudente di partenza;
        // true = osservata: mediane delle costanti di decadimento (potenza) degli echi sottodensi misurate da NN4SA (EM64)
        // durante le Perseidi 2026 (HamSCI MSQP, R. Suggs NN4NT, gruppo di lavoro del 4/11/2026): 148 ms a 28,145 MHz (41 echi),
        // 78 ms a 50,260 MHz (1198), 53 ms a 144,150 MHz (59). Interpolazione lineare in scala log-log; sotto 28 MHz si prolunga
        // il tratto 10-6 m, sopra 144 MHz (nessuna misura) si torna a lambda^2, che da' durate piu' brevi (prudente).
        public static bool DurationObserved = false;
        static readonly double[] ObsF = { 28.145, 50.260, 144.150 };
        static readonly double[] ObsMs = { 148, 78, 53 };

        // durata tipica osservata (ms) alla frequenza f secondo le misure MSQP
        public static double ObservedDurationMs(double fMHz)
        {
            if (fMHz >= ObsF[2]) return ObsMs[2] * Math.Pow(ObsF[2] / fMHz, 2.0);
            int i = fMHz < ObsF[1] ? 0 : 1;
            double p = Math.Log(ObsMs[i + 1] / ObsMs[i]) / Math.Log(ObsF[i + 1] / ObsF[i]);
            return ObsMs[i] * Math.Pow(fMHz / ObsF[i], p);
        }

        public static double DurationScale(double fromMHz, double toMHz)
        {
            if (DurationObserved) return ObservedDurationMs(toMHz) / ObservedDurationMs(fromMHz);
            return Math.Pow(fromMHz / toMHz, 2.0);
        }

        // Durata utile dei ping in funzione del margine (approvato dall'autore il 10/12/2026).
        // Coefficiente di diffusione ambipolare alla quota h (Greenhow e Neufeld 1955): log10 D = 0,067 h - 5,6 (h in km, D in m^2/s)
        public static double DiffusionM2s(double hKm)
        {
            return Math.Pow(10, 0.067 * hKm - 5.6);
        }

        // costante di decadimento della potenza di un eco sottodenso (McKinley 1961; ITU-R P.843):
        // ampiezza ~ exp(-t/T), T = lambda^2 sec^2(phi) / (16 pi^2 D); potenza ~ exp(-t/tau), tau = T/2. sec^2 limitato a phi = 80 gradi
        public static double PowerDecayMs(double fMHz, double phiDeg, double hKm)
        {
            double lam = 299.792458 / fMHz;
            double c = Math.Cos(Math.Min(Math.Max(phiDeg, 0), 80) * Math.PI / 180.0);
            return 1000.0 * lam * lam / (c * c) / (32 * Math.PI * Math.PI * DiffusionM2s(hKm));
        }

        // tempo in cui la potenza resta sopra la soglia: t = tau ln(P/Psoglia) = tau x margine(dB) / 4,343; 0 se il margine e' negativo
        public static double UsefulPingMs(double tauMs, double marginDb)
        {
            return marginDb <= 0 ? 0 : tauMs * marginDb / (10 * Math.Log10(Math.E));
        }

        // Durata massima di un ping secondo IARU Regione 1 (citata nell'articolo), ms
        public static double PingMaxMs(double fMHz)
        {
            if (fMHz < 60) return 1000;
            if (fMHz < 100) return 500;
            if (fMHz < 300) return 100;
            return 13;
        }
    }
}
