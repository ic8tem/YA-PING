// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - traduzione dell'interfaccia. L'italiano e' la lingua di partenza: le chiavi sono i testi italiani.
// File di traduzione: data/lingue/<codice>.txt (UTF-8), una voce per riga: <chiave italiana><TAB><traduzione>.
// Le righe che iniziano con # sono commenti; in entrambe le colonne la sequenza \n indica un a capo.
// Voce o file mancante: si mostra il testo italiano.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace YAMS
{
    public static class Lang
    {
        public static string Code = "it";

        // codice, nome nella lingua stessa
        public static readonly string[][] Languages =
        {
            new[] { "it", "Italiano" },
            new[] { "en", "English" },
            new[] { "de", "Deutsch" },
            new[] { "fr", "Français" },
            new[] { "es", "Español" },
            new[] { "pt", "Português (Portugal)" },
            new[] { "pt-br", "Português (Brasil)" },
            new[] { "nl", "Nederlands" },
            new[] { "sv", "Svenska" },
            new[] { "nb", "Norsk (bokmål)" },
            new[] { "da", "Dansk" },
            new[] { "is", "Íslenska" },
            new[] { "et", "Eesti" },
            new[] { "lv", "Latviešu" },
            new[] { "lt", "Lietuvių" },
            new[] { "pl", "Polski" },
            new[] { "cs", "Čeština" },
            new[] { "hu", "Magyar" },
            new[] { "ro", "Română" },
            new[] { "el", "Ελληνικά" },
            new[] { "ru", "Русский" },
            new[] { "uk", "Українська" },
            new[] { "tr", "Türkçe" },
            new[] { "af", "Afrikaans" },
            new[] { "ar", "العربية" },
            new[] { "he", "עברית" },
            new[] { "ur", "اردو" },
            new[] { "hi", "हिन्दी" },
            new[] { "bn", "বাংলা" },
            new[] { "th", "ไทย" },
            new[] { "id", "Bahasa Indonesia" },
            new[] { "tl", "Tagalog" },
            new[] { "zh", "中文 (简体)" },
            new[] { "zh-tw", "中文 (繁體)" },
            new[] { "ja", "日本語" },
            new[] { "ko", "한국어" },
            new[] { "sk", "Slovenčina" },   // la 37a lingua, come YAEC, YA-NEC e LIVETROPOVHF (armonizzazione del 27/11/2026)
            new[] { "sl", "Slovenščina" }   // la 38a lingua, come YA-NEC e YA-PROP (23/12/2026)
        };

        // cultura per numeri e date di ogni lingua
        static readonly string[][] Cultures =
        {
            new[] { "it", "it-IT" },
            new[] { "en", "en-GB" },
            new[] { "de", "de-DE" },
            new[] { "fr", "fr-FR" },
            new[] { "es", "es-ES" },
            new[] { "pt", "pt-PT" },
            new[] { "pt-br", "pt-BR" },
            new[] { "nl", "nl-NL" },
            new[] { "sv", "sv-SE" },
            new[] { "nb", "nb-NO" },
            new[] { "da", "da-DK" },
            new[] { "is", "is-IS" },
            new[] { "et", "et-EE" },
            new[] { "lv", "lv-LV" },
            new[] { "lt", "lt-LT" },
            new[] { "pl", "pl-PL" },
            new[] { "cs", "cs-CZ" },
            new[] { "hu", "hu-HU" },
            new[] { "ro", "ro-RO" },
            new[] { "el", "el-GR" },
            new[] { "ru", "ru-RU" },
            new[] { "uk", "uk-UA" },
            new[] { "tr", "tr-TR" },
            new[] { "af", "af-ZA" },
            new[] { "ar", "ar-EG" },
            new[] { "he", "he-IL" },
            new[] { "ur", "ur-PK" },
            new[] { "hi", "hi-IN" },
            new[] { "bn", "bn-BD" },
            new[] { "th", "th-TH" },
            new[] { "id", "id-ID" },
            new[] { "tl", "fil-PH" },
            new[] { "zh", "zh-CN" },
            new[] { "zh-tw", "zh-TW" },
            new[] { "ja", "ja-JP" },
            new[] { "ko", "ko-KR" },
            new[] { "sk", "sk-SK" },
            new[] { "sl", "sl-SI" }
        };

        // il dizionario viene sostituito per intero (lettura sicura anche dai thread secondari)
        static Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);

        public static int IndexOf(string code)
        {
            for (int i = 0; i < Languages.Length; i++) if (string.Equals(Languages[i][0], code, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // codice canonico (pt-BR, zh-TW con le maiuscole giuste) o null
        static string Canonical(string code) { int i = IndexOf(code); return i < 0 ? null : Languages[i][0]; }

        // Lingua all'avvio: quella salvata in config.ini (chiave "lingua"); al primo avvio quella del sistema, se prevista, altrimenti l'italiano
        public static void Init(string saved)
        {
            string code = Canonical((saved ?? "").Trim());
            if (code == null)
            {
                code = "it";
                try
                {
                    CultureInfo ui = CultureInfo.CurrentUICulture;
                    string name = ui.Name, os = ui.TwoLetterISOLanguageName.ToLowerInvariant();
                    // varianti: portoghese del Brasile, cinese tradizionale (Taiwan, Hong Kong, Macao, Hant)
                    if (name.StartsWith("pt-BR", StringComparison.OrdinalIgnoreCase)) os = "pt-br";
                    else if (os == "zh" && (name.Contains("TW") || name.Contains("HK") || name.Contains("MO") || name.Contains("Hant"))) os = "zh-tw";
                    if (Canonical(os) != null) code = Canonical(os);
                }
                catch { }
            }
            Load(code);
            ApplyCulture();
        }

        // Carica la lingua (per "it" nessun file: si usano le chiavi)
        public static void Load(string code)
        {
            code = Canonical(code) ?? "it";
            Dictionary<string, string> m = new Dictionary<string, string>(StringComparer.Ordinal);
            if (code != "it")
            {
                string file = FindFile(code);
                if (file != null)
                {
                    try
                    {
                        foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                        {
                            string l = raw.TrimEnd('\r');
                            if (l.Length > 0 && l[0] == '﻿') l = l.Substring(1);
                            if (l.Length == 0 || l.StartsWith("#")) continue;
                            int tab = l.IndexOf('\t');
                            if (tab <= 0) continue;
                            string key = Unescape(l.Substring(0, tab));
                            string val = Unescape(l.Substring(tab + 1));
                            if (val.Trim().Length == 0) continue;   // traduzione vuota: resta l'italiano
                            m[key] = Program.LinguaSegnata ? "⟦" + val + "⟧" : val;
                        }
                    }
                    catch { }
                }
            }
            map = m;
            Code = code;
        }

        static string FindFile(string code)
        {
            string[] dirs =
            {
                Path.Combine(AppPaths.DataDir, "lingue"),
                Path.Combine(AppContext.BaseDirectory, "data", "lingue"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "data", "lingue"))
            };
            foreach (string d in dirs)
            {
                try
                {
                    string f = Path.Combine(d, code + ".txt");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return null;
        }

        // la sequenza di due caratteri \n diventa un a capo
        public static string Unescape(string s) { return s.Replace("\\n", "\n"); }
        public static string Escape(string s) { return s.Replace("\r\n", "\n").Replace("\n", "\\n"); }

        // Testo tradotto (o l'italiano se manca la traduzione)
        public static string T(string it)
        {
            if (string.IsNullOrEmpty(it)) return it;
            string t;
            Dictionary<string, string> m = map;
            if (m.TryGetValue(it, out t)) return t;
            if (Mancante != null && Code != "it") Mancante(it);
            return it;
        }

        /// <summary>Solo per la prova delle lingue (--prova-lingue): riceve ogni testo chiesto e non tradotto.</summary>
        public static Action<string> Mancante;

        /// <summary>Vero se c'è una traduzione (in italiano sempre falso).</summary>
        public static bool Ha(string it) { return map.ContainsKey(it); }

        // Testo tradotto con segnaposto {0}, {1}, ... (numeri e date secondo la cultura della lingua scelta)
        public static string F(string it, params object[] args)
        {
            string t = T(it);
            try { return string.Format(CultureInfo.CurrentCulture, t, args); }
            catch (FormatException)
            {
                // traduzione con segnaposto sbagliati: si usa il testo italiano
                try { return string.Format(CultureInfo.CurrentCulture, it, args); } catch (FormatException) { return it; }
            }
        }

        // Cultura per numeri e date della lingua scelta (anche per i thread secondari).
        // La lettura dei file di dati usa sempre InvariantCulture.
        public static void ApplyCulture()
        {
            string name = "it-IT";
            foreach (string[] c in Cultures) if (c[0] == Code) name = c[1];
            try
            {
                CultureInfo ci = CultureInfo.GetCultureInfo(name);
                CultureInfo.CurrentCulture = ci;
                CultureInfo.CurrentUICulture = ci;
                CultureInfo.DefaultThreadCurrentCulture = ci;
                CultureInfo.DefaultThreadCurrentUICulture = ci;
            }
            catch { }
        }
    }

    /// <summary>Messaggio con i suoi valori, tradotto quando si mostra: dopo un cambio di lingua si riscrive nella lingua nuova.
    /// Fra i valori ci può essere un'altra Frase.</summary>
    public sealed class Frase
    {
        readonly string chiave; readonly object[] valori;
        public Frase(string chiave, params object[] valori) { this.chiave = chiave; this.valori = valori; }
        public override string ToString() { return valori == null || valori.Length == 0 ? Lang.T(chiave) : Lang.F(chiave, valori); }
    }
}
