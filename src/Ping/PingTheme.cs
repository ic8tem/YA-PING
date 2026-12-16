// YA-PING - colori della finestra A, presi dai bozzetti approvati il 13/12/2026 (scuro e «Tema chiaro»).
// Licenza GNU GPL v3 o successiva.
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace YAPING
{
    public static class PingTheme
    {
        public static bool Light;
        public static Color Back, Panel, Head, Line, Edge, Key, Fore, Muted, West, East, Ok, Sel, SelFore, Ink, Trace, Me, Red, TxRow;
        public const string Font = "Inter, Segoe UI, DejaVu Sans, sans-serif";
        public const string Mono = "Consolas, DejaVu Sans Mono, Menlo, monospace";

        static PingTheme() { Set(false); }

        static Color C(string hex) => Color.Parse(hex);

        public static void Set(bool light)
        {
            Light = light;
            if (!light)
            {
                Back = C("#161230"); Panel = C("#1C1740"); Head = C("#221C47"); Line = C("#2A2454"); Edge = C("#3A3270"); Key = C("#2B2160");
                Fore = C("#EEEBFA"); Muted = C("#B3ADD6"); West = C("#38BDF8"); East = C("#FB923C"); Ok = C("#86EFAC"); Sel = C("#2B2160");
                SelFore = C("#FFFFFF"); Ink = C("#0E0B22"); Trace = C("#86EFAC"); Red = C("#FF6B6B");
            }
            else
            {
                Back = C("#F0F0F0"); Panel = C("#FFFFFF"); Head = C("#E6E8F0"); Line = C("#DDE2EC"); Edge = C("#C0C9DA"); Key = C("#DDE2EC");
                Fore = C("#000000"); Muted = C("#565D69"); West = C("#1F6FD1"); East = C("#B85F00"); Ok = C("#0B7A3E"); Sel = C("#1F6FD1");
                SelFore = C("#FFFFFF"); Ink = C("#FFFFFF"); Trace = C("#0B7A3E"); Red = C("#C4161C");
            }
            // righe rivolte a me: arancio al 24 % sul pannello (color-mix del bozzetto)
            Me = Mix(East, Panel, 0.24);
            TxRow = Mix(Red, Panel, 0.18);   // riga del messaggio in onda
        }

        public static Color Mix(Color a, Color b, double k) =>
            Color.FromRgb((byte)(a.R * k + b.R * (1 - k)), (byte)(a.G * k + b.G * (1 - k)), (byte)(a.B * k + b.B * (1 - k)));

        public static IBrush B(Color c) => new ImmutableSolidColorBrush(c);
    }
}
