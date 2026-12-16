// YA-PING - parte derivata da YA-MS di Costantino Cerrotta IC8TEM.
// L'autore concede questo file a YA-PING sotto GNU GPL v3 o successiva (vedi LICENSE e NOTICE.md).
// YA-MS - cartelle del programma: tutti i dati stanno nella cartella "data" accanto al programma
// (Windows C:\YA-MS, Linux ~/YA-MS, Mac ~/YA-MS accanto a YA-MS.app). Niente AppData.
using System;
using System.IO;

namespace YAMS
{
    public static class AppPaths
    {
        public const string AppName = "YA-PING";
        // versione dal file VERSION (scritta nell'eseguibile durante la compilazione), senza il codice del commit
        public static readonly string Version = ReadVersion();
        static string ReadVersion()
        {
            try
            {
                System.Reflection.AssemblyInformationalVersionAttribute a = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                    typeof(AppPaths).Assembly, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                string v = a != null ? a.InformationalVersion : typeof(AppPaths).Assembly.GetName().Version.ToString(3);
                int i = v.IndexOf('+');
                return i > 0 ? v.Substring(0, i) : v;
            }
            catch { return "0.0.0"; }
        }
        public const string Author = "a cura di Costantino IC8TEM";
        public static string Title { get { return AppName + " " + Version + " - " + Author; } }

        static string dataDir;

        // Cartella del programma: quella dell'eseguibile; su Mac, quella che contiene YA-MS.app
        public static string AppDir
        {
            get
            {
                string b = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                int i = b.IndexOf(".app" + Path.DirectorySeparatorChar + "Contents", StringComparison.OrdinalIgnoreCase);
                if (i > 0)
                {
                    string bundle = b.Substring(0, i + 4);
                    return Path.GetDirectoryName(bundle) ?? b;
                }
                return b;
            }
        }

        public static string DataDir
        {
            get
            {
                if (dataDir != null) return dataDir;
                dataDir = Path.Combine(AppDir, "data");
                // cartella del programma in sola lettura (Mac: avvio dal DMG o dalla copia protetta di Gatekeeper;
                // Flatpak: /app): i dati vanno in una cartella personale scrivibile, altrimenti il programma non parte
                if (!Writable(dataDir)) { dataDir = FallbackDataDir(); ReadOnlyProgramFolder = true; }
                Directory.CreateDirectory(dataDir);
                SeedFrom(Path.Combine(AppContext.BaseDirectory, "data"));
                // su Mac i dati di partenza sono dentro il pacchetto (Contents/Resources/data)
                SeedFrom(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "data")));
                return dataDir;
            }
        }

        // true se la cartella del programma non e' scrivibile e i dati stanno nella cartella personale
        public static bool ReadOnlyProgramFolder;

        // il programma e' gestito da un gestore di pacchetti che lo aggiorna da se' (Flatpak)
        public static bool PackageManaged { get { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FLATPAK_ID")); } }

        static bool Writable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string t = Path.Combine(dir, ".prova-scrittura-" + Environment.ProcessId);
                File.WriteAllText(t, "");
                File.Delete(t);
                return true;
            }
            catch { return false; }
        }

        // Linux (anche Flatpak): $XDG_DATA_HOME/YA-MS/data (di solito ~/.local/share); Mac: ~/YA-MS/data; Windows: Documenti\YA-MS\data
        static string FallbackDataDir()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), AppName, "data");
            if (OperatingSystem.IsMacOS()) return Path.Combine(home, AppName, "data");
            string xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(xdg)) xdg = Path.Combine(home, ".local", "share");
            return Path.Combine(xdg, AppName, "data");
        }

        // copia i file di partenza mancanti (non sovrascrive quelli gia' presenti o modificati dall'utente)
        static void SeedFrom(string src)
        {
            try
            {
                if (!Directory.Exists(src)) return;
                if (Path.GetFullPath(src).TrimEnd('/', '\\') == Path.GetFullPath(dataDir).TrimEnd('/', '\\')) return;
                foreach (string f in Directory.GetFiles(src))
                {
                    string d = Path.Combine(dataDir, Path.GetFileName(f));
                    if (!File.Exists(d)) File.Copy(f, d);
                }
                // traduzioni dell'interfaccia (data/lingue): sono file del programma, si aggiornano se quelli nuovi sono piu' recenti
                string ls = Path.Combine(src, "lingue");
                if (Directory.Exists(ls))
                {
                    string ld = Path.Combine(dataDir, "lingue");
                    Directory.CreateDirectory(ld);
                    foreach (string f in Directory.GetFiles(ls))
                    {
                        try
                        {
                            string d = Path.Combine(ld, Path.GetFileName(f));
                            if (!File.Exists(d) || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(d)) File.Copy(f, d, true);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        public static string DocDir { get { return Path.Combine(AppDir, "doc"); } }
    }
}
