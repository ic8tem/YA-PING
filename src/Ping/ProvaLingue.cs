// YA-PING - prova delle lingue (Claude, 25/12/2026): apre ogni vista e ogni finestra e cerca i testi non tradotti o tagliati.
//   --prova-lingue <cartella> --lingua <codice> [--segna]
// Con --segna ogni testo tradotto si mostra fra ⟦ e ⟧: quello che resta fuori non passa da Lang (residui.txt), quello chiesto
// a Lang e non tradotto finisce in mancanti.txt. Senza --segna si vedono i testi veri: tagliati.txt elenca quelli che non
// ci stanno. Poi si passa all'italiano a finestra aperta: nella finestra principale non deve restare niente della lingua di prima.
// Licenza GNU GPL v3 o successiva.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using YAMS;

namespace YAPING
{
    public sealed class ProvaLingue
    {
        readonly SortedSet<string> residui = new SortedSet<string>(StringComparer.Ordinal), mancanti = new SortedSet<string>(StringComparer.Ordinal), tagliati = new SortedSet<string>(StringComparer.Ordinal);
        readonly List<string> tutti = new List<string>();
        string dove = "";

        public static async Task<int> Esegui(MshvWindow w, string dir)
        {
            var p = new ProvaLingue();
            Directory.CreateDirectory(dir);
            Lang.Mancante = s => { lock (p.mancanti) p.mancanti.Add(Lang.Escape(s)); };
            string lingua = Lang.Code;
            await Task.Delay(1500);
            await p.Vista(w, dir, "mshv");
            foreach (string pagina in OptionsWindow.Pagine)
            {
                var o = w.ApriOpzioni(pagina);
                o.Show(w);
                await p.Vista(o, dir, "opzioni_" + pagina.Replace(' ', '_'));
                o.Close();
            }
            w.ShowYams();
            await Task.Delay(4000);
            var y = YAMS.MainWindow.Current;
            await y.OgniLinguetta(async nome => await p.Vista(w, dir, "yams_" + nome));
            // cambio di lingua a finestra aperta: verso l'italiano e ritorno
            int rimasti = 0;
            if (lingua != "it")
            {
                w.MostraMshv(); await Task.Delay(300); p.Testi(w, out var prima);
                YAMS.MainWindow.Current.CambiaLingua("it"); await Task.Delay(1500); w.MostraMshv();
                p.Testi(w, out var it);
                var nuovi = new HashSet<string>(it);
                foreach (string s in prima.Distinct()) if (nuovi.Contains(s) && Program.LinguaSegnata && s.Contains('⟦')) { rimasti++; Console.WriteLine("NO   rimasto dopo il cambio: " + s); }
                await w.SaveShot(Path.Combine(dir, "dopo_it.png"));
                YAMS.MainWindow.Current.CambiaLingua(lingua); await Task.Delay(1500); w.MostraMshv();
                p.Testi(w, out var dopo);
                var a = new HashSet<string>(Senza(prima)); var b = new HashSet<string>(Senza(dopo));
                foreach (string s in a.Except(b)) { rimasti++; Console.WriteLine("NO   non torna: " + s); }
            }
            Lang.Mancante = null;
            File.WriteAllLines(Path.Combine(dir, "residui.txt"), p.residui);
            File.WriteAllLines(Path.Combine(dir, "mancanti.txt"), p.mancanti);
            File.WriteAllLines(Path.Combine(dir, "tagliati.txt"), p.tagliati);
            File.WriteAllLines(Path.Combine(dir, "testi.txt"), p.tutti);
            Console.WriteLine(lingua + ": residui " + p.residui.Count + ", mancanti " + p.mancanti.Count + ", tagliati " + p.tagliati.Count + ", cambio di lingua: " + (rimasti == 0 ? "ok" : rimasti + " errori"));
            return rimasti == 0 ? 0 : 1;
        }

        // ore, livelli e gradi cambiano da soli
        static IEnumerable<string> Senza(IEnumerable<string> l) => l.Select(s => Regex.Replace(s, "[0-9]+", "#")).Where(s => !s.Contains('#'));

        async Task Vista(Window w, string dir, string nome)
        {
            await Task.Delay(700);
            dove = nome;
            await MshvWindow.Current.SaveShot(Path.Combine(dir, nome + ".png"), w);
            Testi(w, out var l);
            foreach (string s in l) { tutti.Add(nome + "\t" + Lang.Escape(s)); Controlla(s); }
            foreach (var t in w.GetVisualDescendants().OfType<TextBlock>().Where(x => x.IsEffectivelyVisible && !string.IsNullOrEmpty(x.Text))) Taglio(t, w);
        }

        void Controlla(string s)
        {
            if (!Program.LinguaSegnata) return;
            string r = s;
            while (true) { string n = Regex.Replace(r, "⟦[^⟦⟧]*⟧", " "); if (n == r) break; r = n; }   // anche annidati
            if (Regex.IsMatch(r, @"\p{L}{3,}")) residui.Add(dove + "\t" + Lang.Escape(s));
        }

        void Taglio(TextBlock t, Window w)
        {
            double k = 1;
            var f = new FormattedText(t.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight), t.FontSize, Brushes.White);
            if (t.TextWrapping != TextWrapping.NoWrap) { if (t.MaxLines > 0) { f.MaxTextWidth = Math.Max(1, t.Bounds.Width); if (f.Height > t.Bounds.Height + 3) tagliati.Add(dove + "\t" + Lang.Escape(t.Text)); } return; }
            bool taglio = f.Width * k > t.Bounds.Width + 1.5;
            for (Visual v = t; !taglio && v != null && v != w; v = v.GetVisualParent())
            {
                if (!(v is Control c) || !(v.GetVisualParent() is Visual pa) || c is ScrollContentPresenter || pa is ScrollContentPresenter) break;
                var o = t.TranslatePoint(new Point(0, 0), pa);
                if (o.HasValue && (o.Value.X + f.Width > pa.Bounds.Width + 1.5 || o.Value.X < -1.5)) taglio = true;
            }
            if (taglio) tagliati.Add(dove + "\t" + Lang.Escape(t.Text));
        }

        void Testi(Window w, out List<string> l)
        {
            l = new List<string>();
            if (!string.IsNullOrEmpty(w.Title)) l.Add(w.Title);
            var visti = new HashSet<object>();
            foreach (var c in w.GetVisualDescendants().OfType<Control>().ToList()) if (c.IsEffectivelyVisible) Uno(c, l, visti);
        }

        void Uno(object o, List<string> l, HashSet<object> visti)
        {
            if (o == null) return;
            if (o is string s) { if (s.Trim() != "") l.Add(s); return; }
            if (!visti.Add(o) || !(o is Control c)) return;
            switch (c)
            {
                case TextBlock t: Uno(t.Text, l, visti); break;
                case TextBox b: Uno(b.Watermark, l, visti); break;   // quello che c'è scritto lo scrive l'utente
                case ComboBox b: Uno(b.PlaceholderText, l, visti); foreach (var x in b.Items) if (b.ItemTemplate == null) Uno(x, l, visti); break;
                case MenuItem m: Uno(m.Header, l, visti); break;
                case TableView v:
                    foreach (string x in v.Columns) Uno(x, l, visti);
                    foreach (string x in v.HeaderTips ?? new string[0]) Uno(x, l, visti);
                    foreach (var r in v.Rows) { foreach (string x in r.Cells) Uno(x, l, visti); foreach (string x in r.CellTips ?? new string[0]) Uno(x, l, visti); }
                    break;
                case SimpleChart g:
                    foreach (string x in new[] { g.Title, g.YLabel, g.Y2Label, g.XRow1Name, g.XRow2Name }) Uno(x, l, visti);
                    foreach (var x in g.Series) Uno(x.Name, l, visti);
                    break;
                case ContentControl k: Uno(k.Content, l, visti); break;
                case Panel p: foreach (var x in p.Children) Uno(x, l, visti); break;
                case Decorator d: Uno(d.Child, l, visti); break;
            }
            Uno(ToolTip.GetTip(c), l, visti);
            if (c is Button bt && bt.Flyout is MenuFlyout mf) foreach (var x in mf.Items) Uno(x, l, visti);
            else if (c is Button bf && bf.Flyout is Flyout fl) Uno(fl.Content, l, visti);
        }
    }
}
